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

/// <summary>Start and stop tests and update the live chart and metrics.</summary>
public partial class LiveViewModel : ViewModelBase
{
    private readonly Func<IIperfTestService> _testService;
    private readonly StartViewModel _start;
    private readonly TestConfigViewModel _config;
    private CancellationTokenSource? _cts;

    // Measurements by direction for averages and totals.
    private readonly List<Measurement> _send = [];
    private readonly List<Measurement> _receive = [];
    private TestConfig _displayConfig = new();
    private IReadOnlyList<TestResult> _comparisons = [];

    /// <summary>Maximum number of additional runs overlaid on the chart.</summary>
    public const int MaxComparisons = 3;

    /// <summary>Maximum stream count for individual chart lines; larger runs show the aggregate.</summary>
    public const int MaxStreamLines = 16;

    // Individual stream lines and comparison lines are combined into Series.
    private readonly SortedDictionary<(Direction, int), LineSeries<ObservablePoint>> _streamSeries = [];
    private readonly List<ISeries> _comparisonSeries = [];
    private SKColor _sendColor = new(0x4F, 0x6B, 0xED);
    private SKColor _receiveColor = new(0x14, 0xB8, 0xA6);

    /// <summary>The current run contains per-stream measurements.</summary>
    [ObservableProperty] private bool _hasStreams;

    /// <summary>Show individual stream lines alongside the aggregate.</summary>
    [ObservableProperty] private bool _showStreams;

    partial void OnShowStreamsChanged(bool value) => RebuildSeries();

    /// <summary>Comparison line colors supplied by the theme.</summary>
    public SKColor[] ComparisonColors { get; private set; } =
        [new(0xF5, 0x9E, 0x0B), new(0xEC, 0x48, 0x99), new(0x8B, 0x5C, 0xF6)];

    /// <summary>A test has completed successfully and is ready for history and export.</summary>
    public event Action<TestResult>? ResultCompleted;

    /// <summary>The run currently displayed, either just completed or selected from history.</summary>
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

        // Enable Start when iperf3 is available and a host is provided.
        _start.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(StartViewModel.Status)) StartStopCommand.NotifyCanExecuteChanged(); };
        _config.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(TestConfigViewModel.Host)) StartStopCommand.NotifyCanExecuteChanged(); };
    }

    public ObservableCollection<ObservablePoint> SendPoints { get; } = [];
    public ObservableCollection<ObservablePoint> ReceivePoints { get; } = [];
    /// <summary>The first two series represent the current send and receive data, followed by comparisons.</summary>
    public ObservableCollection<ISeries> Series { get; }

    public Axis[] XAxes { get; } = [new Axis { MinLimit = 0, MaxLimit = 10, MinStep = 1 }];
    public Axis[] YAxes { get; } = [new Axis { MinLimit = 0 }];

    private static Localization L => Localization.Instance;

    // Render the status message again when the language changes.
    private Func<string> _message = () => L["StatusReady"];

    /// <summary>Axis and series names in the active language.</summary>
    private void SetText()
    {
        XAxes[0].Name = L["TimeAxis"];
        YAxes[0].Name = L["UnitMbit"];
        Series[0].Name = L["Send"];
        Series[1].Name = L["Receive"];
    }

    /// <summary>Refresh chart labels and the displayed run when language changes.</summary>
    private void OnLanguageChanged()
    {
        SetText();
        OnPropertyChanged(nameof(StartStopText));
        var message = _message;
        var isError = IsError;
        if (!IsRunning && CurrentResult is { } e)
        {
            Display(e);
            SetComparison(_comparisons);
        }
        Report(message, isError);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText))]
    private bool _isRunning;

    public string StartStopText => IsRunning ? L["Stop"] : L["Start"];

    /// <summary>Short status message shown below the chart.</summary>
    [ObservableProperty] private string _statusText = Localization.Instance["StatusReady"];

    [ObservableProperty] private bool _isError;

    /// <summary>Progress as a percentage of the test duration.</summary>
    [ObservableProperty] private double _progress;

    // Metrics.
    [ObservableProperty] private string _currentSend = "–";
    [ObservableProperty] private string _averageSend = "–";
    [ObservableProperty] private string _currentReceive = "–";
    [ObservableProperty] private string _averageReceive = "–";
    [ObservableProperty] private bool _showSend = true;
    [ObservableProperty] private bool _showReceive;
    [ObservableProperty] private string? _retransmits;
    [ObservableProperty] private string? _jitter;
    [ObservableProperty] private string? _loss;

    /// <summary>Maximum number of automatic retries when the server is busy.</summary>
    public const int MaxRetries = 3;

    /// <summary>Time to wait before a retry, in seconds. Tests use zero.</summary>
    public int RetryDelaySeconds { get; set; } = 5;

    private bool CanStart() =>
        IsRunning || (_start.Status is { Usable: true } && !string.IsNullOrWhiteSpace(_config.Host));

    /// <summary>Start a test or stop the running test.</summary>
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
        var issues = IperfArguments.Validate(config, version);
        if (issues.Count > 0)
        {
            var h = issues[0];
            Report(() => L.T(h.Key, h.Values), isError: true);
            return;
        }

        _config.Save();
        Reset(config);
        CurrentResult = null;
        var started = DateTimeOffset.Now;
        IsRunning = true;
        _config.IsEditable = false;
        Report(() => L["StatusConnecting"]);
        _cts = new CancellationTokenSource();

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                ErrorEvent? errorEvent = null;
                await foreach (var e in _testService().StartAsync(path, version, config, _cts.Token))
                {
                    if (e is ErrorEvent f) errorEvent = f;
                    else HandleEvent(e, config);

                    if (e is CompletedEvent end)
                        Complete(new TestResult
                        {
                            Timestamp = started,
                            Configuration = config,
                            IperfVersion = version.ToString(),
                            Points = [.. _send, .. _receive],
                            Summary = end.Summary,
                        });
                }

                // Retry a busy server after a short pause; otherwise display the error.
                if (errorEvent is { Kind: ErrorKind.ServerBusy } && attempt <= MaxRetries
                    && await RetryAsync(attempt, _cts.Token))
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

    /// <summary>Display a saved test in the chart and metrics.</summary>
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
        Report(() => L.T("StatusRunFrom", result.Timestamp.ToString(L["ShortDate"], System.Globalization.CultureInfo.InvariantCulture)));
    }

    /// <summary>Overlay up to <see cref="MaxComparisons"/> previous runs as dashed lines.</summary>
    public void SetComparison(IReadOnlyList<TestResult> runs)
    {
        _comparisons = [.. runs.Take(MaxComparisons)];
        _comparisonSeries.Clear();

        for (var i = 0; i < _comparisons.Count; i++)
        {
            var run = _comparisons[i];
            foreach (var direction in run.Points.Select(p => p.Direction).Distinct().Order())
            {
                var values = run.Points.Where(p => p.Direction == direction).OrderBy(p => p.Second)
                    .Select(p => new ObservablePoint(p.Second, p.MbitPerSecond));
                var line = CreateLine($"{run.Timestamp:HH:mm} {(direction == Direction.Send ? "↑" : "↓")}", [.. values]);
                line.Stroke = new SolidColorPaint(ComparisonColors[i], 2) { PathEffect = new LiveChartsCore.SkiaSharpView.Painting.Effects.DashEffect([6, 4]) };
                _comparisonSeries.Add(line);
            }
        }
        RebuildSeries();
        UpdateXAxis();
    }

    /// <summary>Order the aggregate, individual stream and comparison lines.</summary>
    private void RebuildSeries()
    {
        while (Series.Count > 2)
            Series.RemoveAt(Series.Count - 1);
        if (ShowStreams)
            foreach (var line in _streamSeries.Values)
                Series.Add(line);
        foreach (var line in _comparisonSeries)
            Series.Add(line);
    }

    /// <summary>Use lighter shades of the directional color for individual streams so the aggregate stands out.</summary>
    private void SetStreamColors()
    {
        foreach (var ((direction, index), line) in _streamSeries)
        {
            var count = _streamSeries.Keys.Count(k => k.Item1 == direction);
            var baseColor = direction == Direction.Send ? _sendColor : _receiveColor;
            var fraction = 0.6f * index / Math.Max(1, count - 1); // Blend up to 60% white.
            byte Blend(byte k) => (byte)(k + (255 - k) * fraction);
            line.Stroke = new SolidColorPaint(new SKColor(Blend(baseColor.Red), Blend(baseColor.Green), Blend(baseColor.Blue), 200), 1.5f);
            line.Fill = null;
        }
    }

    /// <summary>Extend the horizontal axis to the longest displayed run.</summary>
    private void UpdateXAxis()
    {
        var longest = _comparisons.Select(v => Math.Max(v.Configuration.DurationSeconds,
                v.Points.Select(p => p.Second).DefaultIfEmpty(0).Max()))
            .Append(_displayConfig.DurationSeconds).Max();
        var last = _send.Concat(_receive).Select(p => p.Second).DefaultIfEmpty(0).Max();
        XAxes[0].MaxLimit = Math.Max(longest, last);
    }

    /// <summary>Count down to the retry and return <c>false</c> on cancellation.</summary>
    private async Task<bool> RetryAsync(int attempt, CancellationToken ct)
    {
        try
        {
            for (var s = RetryDelaySeconds; s > 0; s--)
            {
                var remaining = s;
                Report(() => L.T("StatusBusyCountdown", remaining, attempt, MaxRetries));
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        if (ct.IsCancellationRequested) return false;
        Report(() => L["StatusConnecting"]);
        return true;
    }

    /// <summary>Stop the running test, including when closing the window.</summary>
    public void Stop() => _cts?.Cancel();

    /// <summary>Display an incoming server run using the same chart and history as client tests.</summary>
    public void BeginIncoming(TestConfig config)
    {
        Reset(config);
        CurrentResult = null;
        IsRunning = true;
        HandleEvent(new ConnectedEvent(null), config);
    }

    public void ShowIncomingEvent(IperfEvent value, TestConfig config) => HandleEvent(value, config);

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
                Report(() => L["StatusRunning"]);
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
                Report(() => ErrorText(f), isError: f.Kind != ErrorKind.Stopped);
                break;
        }
    }

    private void Add(Measurement p)
    {
        var (measurements, points) = p.Direction == Direction.Send ? (_send, SendPoints) : (_receive, ReceivePoints);
        measurements.Add(p);
        // Preserve actual interval times, including a short final interval.
        if (p.Second > XAxes[0].MaxLimit) XAxes[0].MaxLimit = p.Second;
        points.Add(new ObservablePoint(p.Second, p.MbitPerSecond));

        if (p.StreamBits is not { Count: > 1 and <= MaxStreamLines } streams)
            return;
        var added = false;
        for (var i = 0; i < streams.Count; i++)
        {
            if (!_streamSeries.TryGetValue((p.Direction, i), out var line))
            {
                var name = $"{(p.Direction == Direction.Send ? "↑" : "↓")} Stream {i + 1}";
                line = CreateLine(name, new ObservableCollection<ObservablePoint>());
                _streamSeries[(p.Direction, i)] = line;
                added = true;
            }
            ((ObservableCollection<ObservablePoint>)line.Values!).Add(new ObservablePoint(p.Second, streams[i] / 1_000_000d));
        }
        if (added)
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

        var all = _send.Concat(_receive).ToList();
        if (_displayConfig.Protocol == Protocol.Tcp)
        {
            // Live retransmits are available for the local sender. Receiver-only intervals lack this metric.
            var measured = _send.Count > 0 ? _send : _receive;
            Retransmits = measured.Count > 0 && measured.All(p => p.Retransmits.HasValue)
                ? measured.Sum(p => p.Retransmits!.Value).ToString() : "–";
        }
        if (all.LastOrDefault(p => p.JitterMs is not null) is { } j)
            Jitter = Units.Milliseconds(j.JitterMs!.Value);
        if (all.LastOrDefault(p => p.LossPercent is not null) is { } v)
            Loss = Units.Percent(v.LossPercent!.Value);
    }

    /// <summary>Use the final throughput reported by iperf3 for each direction.</summary>
    private void DisplaySummary(IReadOnlyList<Measurement> summary)
    {
        AverageSend = summary.FirstOrDefault(p => p.Direction == Direction.Send) is { } send
            ? Units.Rate(send.BitsPerSecond) : "–";
        AverageReceive = summary.FirstOrDefault(p => p.Direction == Direction.Receive) is { } receive
            ? Units.Rate(receive.BitsPerSecond) : "–";
        if (_displayConfig.Protocol == Protocol.Tcp)
            Retransmits = summary.Count > 0 && summary.All(p => p.Retransmits.HasValue)
                ? summary.Sum(p => p.Retransmits!.Value).ToString() : "–";
        if (_displayConfig.Protocol == Protocol.Udp)
        {
            var lastJitter = summary.LastOrDefault(p => p.JitterMs.HasValue)?.JitterMs;
            var lastLoss = summary.LastOrDefault(p => p.LossPercent.HasValue)?.LossPercent;
            Jitter = lastJitter.HasValue ? Units.Milliseconds(lastJitter.Value) : "–";
            Loss = lastLoss.HasValue ? Units.Percent(lastLoss.Value) : "–";
        }

        Report(() => L.T("StatusDone", string.Join("  ",
            summary.Select(p => (p.Direction == Direction.Send ? "↑ " : "↓ ") + Units.Rate(p.BitsPerSecond)))));
    }

    private static string ErrorText(ErrorEvent f) => f.Kind switch
    {
        ErrorKind.Unreachable => L["ErrorUnreachable"],
        ErrorKind.UnknownHost => L["ErrorUnknownHost"],
        ErrorKind.Timeout => L["ErrorTimeout"],
        ErrorKind.ServerBusy => L["ErrorServerBusy"],
        ErrorKind.Disconnected => L["ErrorDisconnected"],
        ErrorKind.Stopped => L["ErrorStopped"],
        ErrorKind.UnexpectedExit => L.T("ErrorUnexpectedExit", f.Message),
        _ => L.T("ErrorIperf", f.Message), // Original iperf3 message.
    };

    /// <summary>Display an external message, such as an export result.</summary>
    public void ReportStatus(Func<string> text, bool isError = false) => Report(text, isError);

    /// <summary>Store the status message factory so language changes can refresh it.</summary>
    private void Report(Func<string> text, bool isError = false)
    {
        _message = text;
        StatusText = text();
        IsError = isError;
    }

    private void Reset(TestConfig config)
    {
        _send.Clear();
        _receive.Clear();
        SendPoints.Clear();
        ReceivePoints.Clear();
        _streamSeries.Clear();
        HasStreams = false;
        RebuildSeries();
        _displayConfig = config;
        UpdateXAxis();
        Progress = 0;
        CurrentSend = AverageSend = CurrentReceive = AverageReceive = "–";
        ShowSend = config.IsServer ? config.Reverse || config.Bidirectional : !config.Reverse;
        ShowReceive = config.IsServer ? !config.Reverse || config.Bidirectional : config.Reverse || config.Bidirectional;
        Retransmits = config.Protocol == Protocol.Tcp ? "–" : null;
        Jitter = Loss = config.Protocol == Protocol.Udp ? "–" : null;
    }

    /// <summary>Set chart colors, gradient fills, axes and grid lines according to the current theme.</summary>
    public void SetColors(SKColor send, SKColor receive, SKColor text, SKColor gridColor, SKColor[]? comparisonColors = null)
    {
        if (comparisonColors is { Length: >= MaxComparisons })
        {
            ComparisonColors = comparisonColors;
            SetComparison(_comparisons); // Vergleichslinien in neuen Farben added aufbauen
        }

        _sendColor = send;
        _receiveColor = receive;
        SetStreamColors();

        foreach (var (series, readColor) in new[] { (Series[0], send), (Series[1], receive) })
        {
            var line = (LineSeries<ObservablePoint>)series;
            line.Stroke = new SolidColorPaint(readColor, 3);
            line.Fill = new LinearGradientPaint([readColor.WithAlpha(90), readColor.WithAlpha(0)], new SKPoint(0.5f, 0), new SKPoint(0.5f, 1));
        }

        foreach (var achse in XAxes.Concat(YAxes))
        {
            achse.LabelsPaint = new SolidColorPaint(text);
            achse.NamePaint = new SolidColorPaint(text);
            achse.TextSize = 12;
            achse.NameTextSize = 12;
        }
        YAxes[0].SeparatorsPaint = new SolidColorPaint(gridColor, 1);
        XAxes[0].SeparatorsPaint = null;
    }

    private static LineSeries<ObservablePoint> CreateLine(string name, IReadOnlyCollection<ObservablePoint> values) => new()
    {
        Name = name,
        Values = values,
        GeometrySize = 0,
        LineSmoothness = 0,
        Fill = null,
        // Include units in tooltips.
        XToolTipLabelFormatter = p => MainViewModel.FormatSeconds(p.Coordinate.SecondaryValue),
        YToolTipLabelFormatter = p => MainViewModel.FormatMbit(p.Coordinate.PrimaryValue),
    };
}
