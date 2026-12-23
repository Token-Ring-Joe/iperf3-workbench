using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using LiveChartsCore;
using LiveChartsCore.Defaults;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using Iperf3Gui.Services;
using SkiaSharp;

namespace Iperf3Gui.ViewModels;

/// <summary>Startet und stoppt Tests, füllt das Live-Chart und die Kennzahlen.</summary>
public partial class LiveViewModel : ViewModelBase
{
    private readonly Func<IIperfTestService> _testService;
    private readonly StartViewModel _start;
    private readonly TestConfigViewModel _config;
    private CancellationTokenSource? _cts;

    // Messwerte je Direction für Durchschnitt und Summen
    private readonly List<Measurement> _send = [];
    private readonly List<Measurement> _receive = [];
    private TestConfig _anzeigeConfig = new();
    private IReadOnlyList<TestResult> _vergleich = [];

    /// <summary>Höchstzahl der Läufe, die zusätzlich im Chart liegen.</summary>
    public const int MaxComparisons = 3;

    /// <summary>Bis zu so vielen Streams je Direction gibt es Einzellinien, darüber nur die Summe.</summary>
    public const int MaxStreamLines = 16;

    // Einzellinien je (Direction, Stream-Nr.) und Vergleichslinien; Series wird daraus zusammengesetzt
    private readonly SortedDictionary<(Direction, int), LineSeries<ObservablePoint>> _streamSerien = [];
    private readonly List<ISeries> _vergleichSerien = [];
    private SKColor _farbeSenden = new(0x4F, 0x6B, 0xED);
    private SKColor _farbeEmpfangen = new(0x14, 0xB8, 0xA6);

    /// <summary>Der angezeigte Lauf hat Einzelwerte je Stream (Schalter sichtbar).</summary>
    [ObservableProperty] private bool _hasStreams;

    /// <summary>Einzellinien je Stream zusätzlich zur Summe zeigen.</summary>
    [ObservableProperty] private bool _showStreams;

    partial void OnShowStreamsChanged(bool value) => RebuildSeries();

    /// <summary>Linienfarben der Vergleichsläufe (vom Theme gesetzt).</summary>
    public SKColor[] ComparisonColors { get; private set; } =
        [new(0xF5, 0x9E, 0x0B), new(0xEC, 0x48, 0x99), new(0x8B, 0x5C, 0xF6)];

    /// <summary>Ein Test ist erfolgreich beendet; Result für History und Export.</summary>
    public event Action<TestResult>? ResultCompleted;

    /// <summary>Gerade angezeigter Lauf (zuletzt beendet oder aus dem History gewählt).</summary>
    [ObservableProperty] private TestResult? _currentResult;

    public LiveViewModel(Func<IIperfTestService> testService, StartViewModel start, TestConfigViewModel config)
    {
        _testService = testService;
        _start = start;
        _config = config;

        Series =
        [
            CreateLine(L["Send"], SendPoints),
            CreateLine(L["Receive"], ReceivePoints),
        ];
        SetText();
        L.LanguageChanged += OnLanguageChanged;

        // Start-Knopf erst aktiv, wenn iperf3 da ist und ein Host eingetragen ist
        _start.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartViewModel.Status)) StartStopCommand.NotifyCanExecuteChanged(); };
        _config.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TestConfigViewModel.Host)) StartStopCommand.NotifyCanExecuteChanged(); };
    }

    public ObservableCollection<ObservablePoint> SendPoints { get; } = [];
    public ObservableCollection<ObservablePoint> ReceivePoints { get; } = [];
    /// <summary>Index 0/1: aktueller Lauf (Send/Receive), danach Vergleichsläufe.</summary>
    public ObservableCollection<ISeries> Series { get; }

    public Axis[] XAxes { get; } = [new Axis { MinLimit = 0, MaxLimit = 10, MinStep = 1 }];
    public Axis[] YAxes { get; } = [new Axis { MinLimit = 0 }];

    private static Localization L => Localization.Instance;

    // Erzeugt die aktuelle Statusmeldung; bei Sprachwechsel newEntry ausgewertet
    private Func<string> _message = () => L["StatusBereit"];

    /// <summary>Achsen- und Seriennamen in der aktiven Language.</summary>
    private void SetText()
    {
        XAxes[0].Name = L["AchseZeit"];
        YAxes[0].Name = L["EinheitMbit"];
        Series[0].Name = L["Send"];
        Series[1].Name = L["Receive"];
    }

    /// <summary>Language gewechselt: Texte und (bei angezeigtem Lauf) Zahlenformate auffrischen.</summary>
    private void OnLanguageChanged()
    {
        SetText();
        OnPropertyChanged(nameof(StartStopText));
        var message = _message;
        var fehler = IsError;
        if (!IsRunning && CurrentResult is { } e)
        {
            Display(e);
            SetComparison(_vergleich);
        }
        Report(message, fehler);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText))]
    private bool _isRunning;

    public string StartStopText => IsRunning ? L["Stopp"] : L["Start"];

    /// <summary>Kurze Statusmeldung under dem Chart.</summary>
    [ObservableProperty] private string _statusText = Localization.Instance["StatusBereit"];

    [ObservableProperty] private bool _isError;

    /// <summary>Progress 0–100 % der Testdauer.</summary>
    [ObservableProperty] private double _progress;

    // Kennzahlen
    [ObservableProperty] private string _currentSend = "–";
    [ObservableProperty] private string _averageSend = "–";
    [ObservableProperty] private string _currentReceive = "–";
    [ObservableProperty] private string _averageReceive = "–";
    [ObservableProperty] private bool _showSend = true;
    [ObservableProperty] private bool _showReceive;
    [ObservableProperty] private string? _retransmits;
    [ObservableProperty] private string? _jitter;
    [ObservableProperty] private string? _loss;

    /// <summary>So oft wird bei „Server belegt“ automatisch newEntry versucht.</summary>
    public const int MaxRetries = 3;

    /// <summary>Wartezeit vor einem neuen Versuch in Sekunden (Tests set 0).</summary>
    public int RetryDelaySeconds { get; set; } = 5;

    private bool CanStart() =>
        IsRunning || (_start.Status is { Usable: true } && !string.IsNullOrWhiteSpace(_config.Host));

    /// <summary>Ein Knopf für beides: startet den Test oder stoppt den laufenden.</summary>
    [RelayCommand(CanExecute = nameof(CanStart), AllowConcurrentExecutions = true)]
    private async Task StartStopAsync()
    {
        if (IsRunning)
        {
            Stop();
            return;
        }

        if (_start.Status is not { Usable: true, Path: { } path, Version: { } version })
            return;

        var config = _config.ToConfig();
        var fehler = IperfArguments.Validate(config, version);
        if (fehler.Count > 0)
        {
            var h = fehler[0];
            Report(() => L.T(h.Key, h.Values), fehler: true);
            return;
        }

        _config.Save();
        Reset(config);
        CurrentResult = null;
        var startZeit = DateTimeOffset.Now;
        IsRunning = true;
        _config.IsEditable = false;
        Report(() => L["StatusVerbinde"]);
        _cts = new CancellationTokenSource();

        try
        {
            for (var versuch = 1; ; versuch++)
            {
                ErrorEvent? errorEvent = null;
                await foreach (var e in _testService().StartAsync(path, version, config, _cts.Token))
                {
                    if (e is ErrorEvent f) errorEvent = f;
                    else HandleEvent(e, config);

                    if (e is CompletedEvent end)
                        Complete(new TestResult
                        {
                            Timestamp = startZeit,
                            Configuration = config,
                            IperfVersion = version.ToString(),
                            Points = [.. _send, .. _receive],
                            Summary = end.Summary,
                        });
                }

                // Server belegt: kurz wait und erneut versuchen, sonst Fehler display
                if (errorEvent is { Kind: ErrorKind.ServerBusy } && versuch <= MaxRetries
                    && await RetryAsync(versuch, _cts.Token))
                    continue;

                if (errorEvent is not null)
                    HandleEvent(_cts.IsCancellationRequested ? new ErrorEvent(ErrorKind.Stopped, "") : errorEvent, config);
                break;
            }
        }
        finally
        {
            IsRunning = false;
            _config.IsEditable = true;
            _cts.Dispose();
            _cts = null;
        }
    }

    private void Complete(TestResult result)
    {
        CurrentResult = result;
        ResultCompleted?.Invoke(result);
    }

    /// <summary>Zeigt einen gespeicherten Lauf im Chart und in den Kacheln.</summary>
    public void Display(TestResult result)
    {
        if (IsRunning) return;
        Reset(result.Configuration);
        foreach (var p in result.Points.OrderBy(p => p.Second))
            Add(p);
        UpdateMetrics();
        DisplaySummary(result.Summary);
        Progress = 100;
        CurrentResult = result;
        Report(() => L.T("StatusLaufVom", result.Timestamp.ToString(L["DatumKurz"], System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>Legt bis zu <see cref="MaxComparisons"/> Läufe gestrichelt über das Chart.</summary>
    public void SetComparison(IReadOnlyList<TestResult> runs)
    {
        _vergleich = [.. runs.Take(MaxComparisons)];
        _vergleichSerien.Clear();

        for (var i = 0; i < _vergleich.Count; i++)
        {
            var lauf = _vergleich[i];
            foreach (var direction in lauf.Points.Select(p => p.Direction).Distinct().Order())
            {
                var values = lauf.Points.Where(p => p.Direction == direction).OrderBy(p => p.Second)
                    .Select(p => new ObservablePoint(Math.Round(p.Second), p.MbitPerSecond));
                var createLine = CreateLine($"{lauf.Timestamp:HH:mm} {(direction == Direction.Send ? "↑" : "↓")}", [.. values]);
                createLine.Stroke = new SolidColorPaint(ComparisonColors[i], 2) { PathEffect = new LiveChartsCore.SkiaSharpView.Painting.Effects.DashEffect([6, 4]) };
                _vergleichSerien.Add(createLine);
            }
        }
        RebuildSeries();
        UpdateXAxis();
    }

    /// <summary>Summenlinien, ggf. Einzellinien und Vergleichslinien in dieser Reihenfolge.</summary>
    private void RebuildSeries()
    {
        while (Series.Count > 2)
            Series.RemoveAt(Series.Count - 1);
        if (ShowStreams)
            foreach (var createLine in _streamSerien.Values)
                Series.Add(createLine);
        foreach (var createLine in _vergleichSerien)
            Series.Add(createLine);
    }

    /// <summary>
    /// Dünne CreateLine in einer Abstufung der Richtungsfarbe: Die Summe sticht hervor,
    /// die Streams bleiben untereinander unterscheidbar (Stream 1 kräftig, spätere heller).
    /// </summary>
    private void SetStreamColors()
    {
        foreach (var ((direction, index), createLine) in _streamSerien)
        {
            var anzahl = _streamSerien.Keys.Count(k => k.Item1 == direction);
            var basis = direction == Direction.Send ? _farbeSenden : _farbeEmpfangen;
            var anteil = 0.6f * index / Math.Max(1, anzahl - 1); // 0 … 0,6 Weißanteil
            byte Mischen(byte k) => (byte)(k + (255 - k) * anteil);
            createLine.Stroke = new SolidColorPaint(new SKColor(Mischen(basis.Red), Mischen(basis.Green), Mischen(basis.Blue), 200), 1.5f);
            createLine.Fill = null;
        }
    }

    /// <summary>X-Achse so lang wie der längste angezeigte Lauf.</summary>
    private void UpdateXAxis() =>
        XAxes[0].MaxLimit = _vergleich.Select(v => v.Configuration.DurationSeconds)
            .Append(_anzeigeConfig.DurationSeconds).Max();

    /// <summary>Countdown bis zum neuen Versuch; <c>false</c>, wenn währenddessen stopped wurde.</summary>
    private async Task<bool> RetryAsync(int versuch, CancellationToken ct)
    {
        try
        {
            for (var s = RetryDelaySeconds; s > 0; s--)
            {
                var rest = s;
                Report(() => L.T("StatusBelegtCountdown", rest, versuch, MaxRetries));
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        if (ct.IsCancellationRequested) return false;
        Report(() => L["StatusVerbinde"]);
        return true;
    }

    /// <summary>Laufenden Test terminate (auch beim Schließen des Fensters).</summary>
    public void Stop() => _cts?.Cancel();

    /// <summary>Display an incoming server run using the same chart and history as client tests.</summary>
    public void BeginIncoming(TestConfig config)
    {
        Reset(config);
        CurrentResult = null;
        IsRunning = true;
        HandleEvent(new ConnectedEvent(null), config);
    }

    public void ShowIncomingEvent(IperfEvent value, TestConfig config)
    {
        if (value is IntervalEvent interval)
        {
            XAxes[0].MaxLimit = Math.Max(XAxes[0].MaxLimit ?? 0, Math.Ceiling(interval.Points.Max(p => p.Second)));
        }
        HandleEvent(value, config);
    }

    public void FinishIncoming(TestConfig config, IperfVersion version, DateTimeOffset started, CompletedEvent completed)
    {
        HandleEvent(completed, config);
        IsRunning = false;
        Complete(new TestResult
        {
            Timestamp = started,
            Configuration = config,
            IperfVersion = version.ToString(),
            Points = [.. _send, .. _receive],
            Summary = completed.Summary,
        });
    }

    public void CancelIncoming()
    {
        IsRunning = false;
    }

    private void HandleEvent(IperfEvent e, TestConfig config)
    {
        switch (e)
        {
            case ConnectedEvent:
                Report(() => L["StatusLaeuft"]);
                break;

            case IntervalEvent i:
                foreach (var p in i.Points)
                    Add(p);
                Progress = Math.Min(100, i.Points.Max(p => p.Second) / config.DurationSeconds * 100);
                UpdateMetrics();
                break;

            case CompletedEvent end:
                Progress = 100;
                DisplaySummary(end.Summary);
                break;

            case ErrorEvent f:
                Report(() => ErrorText(f), fehler: f.Kind != ErrorKind.Stopped);
                break;
        }
    }

    private void Add(Measurement p)
    {
        var (liste, points) = p.Direction == Direction.Send ? (_send, SendPoints) : (_receive, ReceivePoints);
        liste.Add(p);
        // Intervals sind nominal 1 s, real etwas länger (z. B. 3,0015 s). Auf ganze Sekunden runden,
        // sonst fällt der letzte ParsePoint aus der festen X-Achse und die Y-Skalierung ignoriert ihn.
        points.Add(new ObservablePoint(Math.Round(p.Second), p.MbitPerSecond));

        if (p.StreamBits is not { Count: > 1 and <= MaxStreamLines } streams)
            return;
        var newEntry = false;
        for (var i = 0; i < streams.Count; i++)
        {
            if (!_streamSerien.TryGetValue((p.Direction, i), out var createLine))
            {
                var name = $"{(p.Direction == Direction.Send ? "↑" : "↓")} Stream {i + 1}";
                createLine = CreateLine(name, new ObservableCollection<ObservablePoint>());
                _streamSerien[(p.Direction, i)] = createLine;
                newEntry = true;
            }
            ((ObservableCollection<ObservablePoint>)createLine.Values!).Add(new ObservablePoint(Math.Round(p.Second), streams[i] / 1_000_000d));
        }
        if (newEntry)
        {
            HasStreams = true;
            SetStreamColors();
            RebuildSeries();
        }
    }

    private void UpdateMetrics()
    {
        ShowSend = _send.Count > 0;
        ShowReceive = _receive.Count > 0;
        if (ShowSend)
        {
            CurrentSend = Units.Rate(_send[^1].BitsPerSecond);
            AverageSend = Units.Rate(_send.Average(p => p.BitsPerSecond));
        }
        if (ShowReceive)
        {
            CurrentReceive = Units.Rate(_receive[^1].BitsPerSecond);
            AverageReceive = Units.Rate(_receive.Average(p => p.BitsPerSecond));
        }

        var alle = _send.Concat(_receive).ToList();
        if (alle.Any(p => p.Retransmits is not null))
            Retransmits = alle.Sum(p => p.Retransmits ?? 0).ToString();
        if (alle.LastOrDefault(p => p.JitterMs is not null) is { } j)
            Jitter = Units.Milliseconds(j.JitterMs!.Value);
        if (alle.LastOrDefault(p => p.LossPercent is not null) is { } v)
            Loss = Units.Percent(v.LossPercent!.Value);
    }

    /// <summary>Am End zählen die Values der Gegenseite (tatsächlich angekommen).</summary>
    private void DisplaySummary(IReadOnlyList<Measurement> summe)
    {
        foreach (var p in summe)
        {
            if (p.Direction == Direction.Send) AverageSend = Units.Rate(p.BitsPerSecond);
            else AverageReceive = Units.Rate(p.BitsPerSecond);
        }
        if (_anzeigeConfig.Protocol == Protocol.Tcp)
            Retransmits = summe.Count > 0 && summe.All(p => p.Retransmits.HasValue)
                ? summe.Sum(p => p.Retransmits!.Value).ToString() : "–";
        if (_anzeigeConfig.Protocol == Protocol.Udp)
        {
            var lastJitter = summe.LastOrDefault(p => p.JitterMs.HasValue)?.JitterMs;
            var lastLoss = summe.LastOrDefault(p => p.LossPercent.HasValue)?.LossPercent;
            Jitter = lastJitter.HasValue ? Units.Milliseconds(lastJitter.Value) : "–";
            Loss = lastLoss.HasValue ? Units.Percent(lastLoss.Value) : "–";
        }

        Report(() => L.T("StatusFertig", string.Join("  ",
            summe.Select(p => (p.Direction == Direction.Send ? "↑ " : "↓ ") + Units.Rate(p.BitsPerSecond)))));
    }

    private static string ErrorText(ErrorEvent f) => f.Kind switch
    {
        ErrorKind.Unreachable => L["FehlerNichtErreichbar"],
        ErrorKind.UnknownHost => L["FehlerHostUnbekannt"],
        ErrorKind.Timeout => L["FehlerZeitueberschreitung"],
        ErrorKind.ServerBusy => L["FehlerServerBelegt"],
        ErrorKind.Disconnected => L["FehlerAbbruch"],
        ErrorKind.Stopped => L["FehlerGestoppt"],
        ErrorKind.UnexpectedExit => L.T("FehlerUnerwartetBeendet", f.Message),
        _ => L.T("FehlerIperf", f.Message), // Originaltext von iperf3 (Englisch)
    };

    /// <summary>Message von außen (z. B. Export) in der Statuszeile display.</summary>
    public void ReportStatus(Func<string> text, bool fehler = false) => Report(text, fehler);

    /// <summary>Setzt die Statusmeldung; der Text wird bei Sprachwechsel newEntry erzeugt.</summary>
    private void Report(Func<string> text, bool fehler = false)
    {
        _message = text;
        StatusText = text();
        IsError = fehler;
    }

    private void Reset(TestConfig config)
    {
        _send.Clear();
        _receive.Clear();
        SendPoints.Clear();
        ReceivePoints.Clear();
        _streamSerien.Clear();
        HasStreams = false;
        RebuildSeries();
        _anzeigeConfig = config;
        UpdateXAxis();
        Progress = 0;
        CurrentSend = AverageSend = CurrentReceive = AverageReceive = "–";
        ShowSend = !config.Reverse;
        ShowReceive = config.Reverse || config.Bidirectional;
        Retransmits = config.Protocol == Protocol.Tcp ? "–" : null;
        Jitter = Loss = config.Protocol == Protocol.Udp ? "–" : null;
    }

    /// <summary>
    /// Setzt die Diagrammfarben passend zum Theme: CreateLine in Richtungsfarbe mit Farbverlauf darunter,
    /// Achsen und Raster dezent.
    /// </summary>
    public void SetColors(SKColor send, SKColor receive, SKColor text, SKColor raster, SKColor[]? vergleich = null)
    {
        if (vergleich is { Length: >= MaxComparisons })
        {
            ComparisonColors = vergleich;
            SetComparison(_vergleich); // Vergleichslinien in neuen Farben newEntry aufbauen
        }

        _farbeSenden = send;
        _farbeEmpfangen = receive;
        SetStreamColors();

        foreach (var (serie, readColor) in new[] { (Series[0], send), (Series[1], receive) })
        {
            var createLine = (LineSeries<ObservablePoint>)serie;
            createLine.Stroke = new SolidColorPaint(readColor, 3);
            createLine.Fill = new LinearGradientPaint([readColor.WithAlpha(90), readColor.WithAlpha(0)], new SKPoint(0.5f, 0), new SKPoint(0.5f, 1));
        }

        foreach (var achse in XAxes.Concat(YAxes))
        {
            achse.LabelsPaint = new SolidColorPaint(text);
            achse.NamePaint = new SolidColorPaint(text);
            achse.TextSize = 12;
            achse.NameTextSize = 12;
        }
        YAxes[0].SeparatorsPaint = new SolidColorPaint(raster, 1);
        XAxes[0].SeparatorsPaint = null;
    }

    private static LineSeries<ObservablePoint> CreateLine(string name, IReadOnlyCollection<ObservablePoint> values) => new()
    {
        Name = name,
        Values = values,
        GeometrySize = 0,
        LineSmoothness = 0.3,
        Fill = null,
        // Tooltip zeigt Values mit Einheit statt nackter Zahlen
        XToolTipLabelFormatter = p => MainViewModel.FormatSeconds(p.Coordinate.SecondaryValue),
        YToolTipLabelFormatter = p => MainViewModel.FormatMbit(p.Coordinate.PrimaryValue),
    };
}
