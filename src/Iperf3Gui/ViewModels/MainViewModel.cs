using System.Text;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>ViewModel des Hauptfensters: setzt Start-Check, Options und Live-Anzeige zusammen.</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IFilePicker _auswahl;
    private readonly ISettingsService _settings;

    public MainViewModel(StartViewModel start, TestConfigViewModel config, LiveViewModel live,
        HistoryViewModel history, IFilePicker auswahl, ISettingsService settings)
    {
        _settings = settings;
        Start = start;
        Config = config;
        Live = live;
        History = history;
        _auswahl = auswahl;

        // Schalter „Streams“ merken
        Live.ShowStreams = settings.Settings.ShowStreams;

        // Export nur, wenn ein fertiger Lauf angezeigt wird
        Live.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LiveViewModel.ShowStreams) && _settings.Settings.ShowStreams != Live.ShowStreams)
            {
                _settings.Settings.ShowStreams = Live.ShowStreams;
                _settings.Save();
            }
            if (e.PropertyName is nameof(LiveViewModel.CurrentResult) or nameof(LiveViewModel.IsRunning))
            {
                ExportCommand.NotifyCanExecuteChanged();
                OnPropertyChanged(nameof(ExportAvailable));
            }
        };

        // Bidirectional nur anbieten, wenn das gefundene iperf3 es unterstützt
        Start.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartViewModel.Status))
                Config.BidirAvailable = Start.Status?.Version?.SupportsBidir ?? true;
        };
    }

    /// <summary>Start-Check für iperf3 inklusive Overlay.</summary>
    public StartViewModel Start { get; }

    /// <summary>Testoptionen.</summary>
    public TestConfigViewModel Config { get; }

    /// <summary>Laufender Test, Chart und Kennzahlen.</summary>
    public LiveViewModel Live { get; }

    /// <summary>Gespeicherte Läufe.</summary>
    public HistoryViewModel History { get; }

    // ---- Darstellung und Language (Kopfzeile) ----

    /// <summary>Aktuelle Darstellung; Änderung wirkt sofort und wird saved.</summary>
    public ThemeChoice Theme
    {
        get => _settings.Settings.Theme;
        set
        {
            if (value == Theme) return;
            _settings.Settings.Theme = value;
            _settings.Save();
            ApplyTheme(value);
            OnPropertyChanged();
            OnPropertyChanged(nameof(ThemeSystem));
            OnPropertyChanged(nameof(ThemeLight));
            OnPropertyChanged(nameof(ThemeDark));
        }
    }

    /// <summary>Menüeintrag „System/Light/Dark“ angeklickt.</summary>
    [RelayCommand]
    private void SetTheme(ThemeChoice wahl) => Theme = wahl;

    // Für die Radio-Menüeinträge (Anzeige des Häkchens)
    public bool ThemeSystem { get => Theme == ThemeChoice.System; set { if (value) Theme = ThemeChoice.System; } }
    public bool ThemeLight { get => Theme == ThemeChoice.Light; set { if (value) Theme = ThemeChoice.Light; } }
    public bool ThemeDark { get => Theme == ThemeChoice.Dark; set { if (value) Theme = ThemeChoice.Dark; } }

    /// <summary>Setzt die Theme-Variante der Anwendung (System folgt dem Betriebssystem).</summary>
    public static void ApplyTheme(ThemeChoice wahl)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = wahl switch
            {
                ThemeChoice.Light => ThemeVariant.Light,
                ThemeChoice.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
    }

    /// <summary>Deutsch aktiv (Segment DE/EN); Änderung wirkt sofort und wird saved.</summary>
    public bool IsGerman
    {
        get => Localization.Instance.Language == "de";
        set => SetLanguage(value ? "de" : "en");
    }

    public bool IsEnglish
    {
        get => !IsGerman;
        set => SetLanguage(value ? "en" : "de");
    }

    private void SetLanguage(string code)
    {
        if (Localization.Instance.Language == code) return;
        _settings.Settings.Language = code;
        _settings.Save();
        Localization.Instance.Set(code);
        OnPropertyChanged(nameof(IsGerman));
        OnPropertyChanged(nameof(IsEnglish));
    }

    /// <summary>Vom Window gesetzt: speichert die Chart-Karte als PNG under dem Path.</summary>
    public Action<string>? ChartAsPng { get; set; }

    /// <summary>Für den Export-Knopf: es gibt einen fertigen Lauf und kein Test läuft.</summary>
    public bool ExportAvailable => CanExport();

    private bool CanExport() => Live.CurrentResult is not null && !Live.IsRunning;

    /// <summary>Exportiert den angezeigten Lauf; Parameter „csv“, „json“ oder „png“.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync(string format)
    {
        if (Live.CurrentResult is not { } result)
            return;
        var path = await _auswahl.SaveAsAsync(Export.FileName(result), format);
        if (path is null)
            return;

        try
        {
            switch (format)
            {
                // UTF-8 mit BOM, damit Excel Umlaute und „↑“ richtig erkennt
                case "csv": await File.WriteAllTextAsync(path, Export.ToCsv(result), new UTF8Encoding(true)); break;
                case "json": await File.WriteAllTextAsync(path, Export.ToJson(result)); break;
                case "png": ChartAsPng?.Invoke(path); break;
            }
            var name = Path.GetFileName(path);
            Live.ReportStatus(() => Localization.Instance.T("StatusExportiert", name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Live.ReportStatus(() => Localization.Instance["StatusExportFehler"], fehler: true);
        }
    }

    /// <summary>Formatiert einen Durchsatz für Tooltips, z. B. „905,0 Mbit/s“.</summary>
    internal static string FormatMbit(double mbit) => $"{mbit:N1} Mbit/s";

    /// <summary>Formatiert einen Timestamp für Tooltips, z. B. „3 s“.</summary>
    internal static string FormatSeconds(double sekunden) => $"{sekunden:0.#} s";
}
