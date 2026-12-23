using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>Locate iperf3 and manage the overlay for a missing or outdated executable.</summary>
public partial class StartViewModel : ViewModelBase
{
    private readonly IIperfLocator locator;
    private readonly IFilePicker filePicker;
    private readonly IEnvironment environment;
    private readonly ISettingsService settings;

    public StartViewModel(IIperfLocator locator, IFilePicker filePicker, IEnvironment environment, ISettingsService settings)
    {
        this.locator = locator;
        this.filePicker = filePicker;
        this.environment = environment;
        this.settings = settings;

        // Refresh composed messages when the language changes.
        L.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(StatusLine));
        };
    }

    private static Localization L => Localization.Instance;

    /// <summary>Most recent detection result, or <c>null</c> while checking.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverlayVisible), nameof(Title), nameof(Text), nameof(CanContinue),
        nameof(ShowInstallHint), nameof(StatusLine))]
    private IperfStatus? _status;

    /// <summary>Whether the user acknowledged the old-version warning for this version.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverlayVisible))]
    private bool _warningAcknowledged;

    /// <summary>Executable detection is in progress.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Text))]
    private bool _isChecking;

    /// <summary>Show the overlay while iperf3 is missing or its warning is unacknowledged.</summary>
    public bool OverlayVisible => Status switch
    {
        null => false,
        { State: IperfState.Ready } => false,
        { State: IperfState.Outdated } => !WarningAcknowledged,
        _ => true,
    };

    /// <summary>Allow continued use with an older version.</summary>
    public bool CanContinue => Status?.State == IperfState.Outdated;

    public bool ShowInstallHint => Status is { Usable: false } or { State: IperfState.Outdated };

    public string Title => IsChecking ? L["StartupSearching"] : Status?.State switch
    {
        IperfState.Outdated => L["StartupOutdatedTitle"],
        IperfState.InvalidPath => L["StartupInvalidPathTitle"],
        IperfState.NotFound => L["StartupMissingTitle"],
        _ => "",
    };

    public string Text => IsChecking ? "" : Status switch
    {
        { State: IperfState.Outdated, Version: var v } =>
            L.T("StartupOutdatedText", v, IperfVersion.Recommended),
        { State: IperfState.InvalidPath } => L["StartupInvalidPathText"],
        { State: IperfState.NotFound } => L["StartupMissingText"],
        _ => "",
    };

    /// <summary>Installation instructions for the current operating system.</summary>
    public string InstallHint => environment.Platform switch
    {
        Platform.Windows => "Chocolatey:  choco install iperf3\nScoop:  scoop install iperf3",
        Platform.MacOS => "Homebrew:  brew install iperf3",
        _ => "Debian/Ubuntu:  sudo apt install iperf3\nFedora:  sudo dnf install iperf3\nArch:  sudo pacman -S iperf3",
    };

    /// <summary>Short description for the main window status bar.</summary>
    public string StatusLine => Status is { Usable: true } s ? $"iperf3 {s.Version} · {s.Path}" : L["StatusUnavailable"];

    /// <summary>Check for iperf3 on startup or when the user retries.</summary>
    [RelayCommand]
    public async Task CheckAsync()
    {
        IsChecking = true;
        try
        {
            Status = await locator.CheckAsync();
            WarningAcknowledged = AlreadyAcknowledged(Status);
        }
        finally
        {
            IsChecking = false;
        }
    }

    /// <summary>Let the user choose an executable and accept it if it is iperf3.</summary>
    [RelayCommand]
    private async Task ChoosePathAsync()
    {
        var path = await filePicker.ChooseIperfAsync();
        if (path is null)
            return;

        Status = await locator.AcceptPathAsync(path);
        WarningAcknowledged = AlreadyAcknowledged(Status);
    }

    /// <summary>Acknowledge the older version and allow limited operation.</summary>
    [RelayCommand]
    private void Continue()
    {
        WarningAcknowledged = true;
        settings.Settings.AcknowledgedOldVersion = Status?.Version?.ToString();
        settings.Save();
    }

    /// <summary>Check whether the warning for this exact version was already acknowledged.</summary>
    private bool AlreadyAcknowledged(IperfStatus status) =>
        status is { State: IperfState.Outdated, Version: { } v } &&
        settings.Settings.AcknowledgedOldVersion == v.ToString();
}
