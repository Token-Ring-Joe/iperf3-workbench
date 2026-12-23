using System.Text;
using Avalonia;
using Avalonia.Styling;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>Main window view model coordinating executable detection, configuration and results.</summary>
public partial class MainViewModel : ViewModelBase
{
    private readonly IFilePicker _filePicker;
    private readonly ISettingsService _settings;

    public MainViewModel(StartViewModel start, TestConfigViewModel config, LiveViewModel live,
        HistoryViewModel history, IFilePicker filePicker, ISettingsService settings)
    {
        _settings = settings;
        Start = start;
        Config = config;
        Profiles = new ProfilesViewModel(settings, config);
        Live = live;
        Server = new ServerViewModel(start, live);
        History = history;
        _filePicker = filePicker;

        // Restore the stream visibility preference.
        Live.ShowStreams = settings.Settings.ShowStreams;

        // Export is available when a completed run is displayed.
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
                OnPropertyChanged(nameof(CanSwitchMode));
            }
        };

        // Enable options supported by the detected executable.
        Start.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StartViewModel.Status))
            {
                Config.BidirAvailable = Start.Status?.Version?.SupportsBidir ?? true;
                Config.Advanced = Start.Status?.Advanced ?? AdvancedCapabilities.None;
                OnPropertyChanged(nameof(CommandLine));
            }
        };
        Config.PropertyChanged += (_, _) => OnPropertyChanged(nameof(CommandLine));
        Server.PropertyChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(CommandLine));
            OnPropertyChanged(nameof(CanSwitchMode));
        };
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ClientMode), nameof(CommandLine))]
    private bool _serverMode;

    public bool ClientMode
    {
        get => !ServerMode;
        set => ServerMode = !value;
    }

    public bool CanSwitchMode => !Live.IsRunning && !Server.IsRunning;

    public ServerViewModel Server { get; }
    public bool WindowsCommunityBuild => OperatingSystem.IsWindows();

    public string CommandLine
    {
        get
        {
            var version = Start.Status?.Version ?? IperfVersion.Recommended;
            var args = ServerMode
                ? IperfServerService.CreateArguments(Server.Address, (int)(Server.Port ?? 5201), version)
                : IperfArguments.Create(Config.ToConfig(), version);
            return IperfArguments.FormatCommand(Start.Status?.Path ?? "iperf3", args, OperatingSystem.IsWindows());
        }
    }

    /// <summary>Executable startup check and overlay.</summary>
    public StartViewModel Start { get; }

    /// <summary>Test options.</summary>
    public TestConfigViewModel Config { get; }
    public ProfilesViewModel Profiles { get; }

    /// <summary>Live test, chart and metrics.</summary>
    public LiveViewModel Live { get; }

    /// <summary>Saved runs.</summary>
    public HistoryViewModel History { get; }

    // Theme and language controls.

    /// <summary>Apply and save the current theme immediately.</summary>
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

    /// <summary>Select the system, light or dark theme.</summary>
    [RelayCommand]
    private void SetTheme(ThemeChoice choice) => Theme = choice;

    // Radio menu selection states.
    public bool ThemeSystem { get => Theme == ThemeChoice.System; set { if (value) Theme = ThemeChoice.System; } }
    public bool ThemeLight { get => Theme == ThemeChoice.Light; set { if (value) Theme = ThemeChoice.Light; } }
    public bool ThemeDark { get => Theme == ThemeChoice.Dark; set { if (value) Theme = ThemeChoice.Dark; } }

    /// <summary>Apply the theme variant, using the operating system theme for System.</summary>
    public static void ApplyTheme(ThemeChoice choice)
    {
        if (Application.Current is { } app)
            app.RequestedThemeVariant = choice switch
            {
                ThemeChoice.Light => ThemeVariant.Light,
                ThemeChoice.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
    }

    /// <summary>Select German or English and save the choice immediately.</summary>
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

    /// <summary>Window callback that saves the chart as PNG.</summary>
    public Action<string>? ChartAsPng { get; set; }

    /// <summary>Export requires a completed run and no active test.</summary>
    public bool ExportAvailable => CanExport();

    private bool CanExport() => Live.CurrentResult is not null && !Live.IsRunning;

    /// <summary>Export the current run in CSV, JSON or PNG format.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync(string format)
    {
        if (Live.CurrentResult is not { } result)
            return;
        var path = await _filePicker.SaveAsAsync(Export.FileName(result), format);
        if (path is null)
            return;

        try
        {
            switch (format)
            {
                // Use UTF-8 with BOM so Excel recognizes accented characters and arrows.
                case "csv": await File.WriteAllTextAsync(path, Export.ToCsv(result), new UTF8Encoding(true)); break;
                case "json": await File.WriteAllTextAsync(path, Export.ToJson(result)); break;
                case "png": ChartAsPng?.Invoke(path); break;
            }
            var name = Path.GetFileName(path);
            Live.ReportStatus(() => Localization.Instance.T("StatusExported", name));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Live.ReportStatus(() => Localization.Instance["StatusExportFailed"], isError: true);
        }
    }

    /// <summary>Format throughput values for chart tooltips.</summary>
    internal static string FormatMbit(double mbit) => $"{mbit:N1} Mbit/s";

    /// <summary>Format elapsed time for chart tooltips.</summary>
    internal static string FormatSeconds(double seconds) => $"{seconds:0.#} s";
}
