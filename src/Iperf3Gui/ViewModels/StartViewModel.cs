using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;

namespace Iperf3Gui.ViewModels;

/// <summary>
/// Start-Check: sucht iperf3 und steuert das Overlay, das bei fehlendem oder
/// veraltetem iperf3 über dem Hauptbildschirm liegt.
/// </summary>
public partial class StartViewModel : ViewModelBase
{
    private readonly IIperfLocator locator;
    private readonly IFilePicker filePicker;
    private readonly IEnvironment umgebung;
    private readonly ISettingsService settings;

    public StartViewModel(IIperfLocator locator, IFilePicker filePicker, IEnvironment umgebung, ISettingsService settings)
    {
        this.locator = locator;
        this.filePicker = filePicker;
        this.umgebung = umgebung;
        this.settings = settings;

        // Sprachwechsel: zusammengesetzte Texte newEntry report
        L.LanguageChanged += () =>
        {
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(Text));
            OnPropertyChanged(nameof(StatusLine));
        };
    }

    private static Localization L => Localization.Instance;

    /// <summary>Letztes Prüfergebnis; <c>null</c>, solange noch geprüft wird.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverlayVisible), nameof(Title), nameof(Text), nameof(CanContinue),
        nameof(ShowInstallHint), nameof(StatusLine))]
    private IperfStatus? _status;

    /// <summary>Nutzer hat den Hinweis zur alten Version weggeklickt (für diese Version, dauerhaft saved).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OverlayVisible))]
    private bool _warningAcknowledged;

    /// <summary>Prüfung läuft gerade.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title), nameof(Text))]
    private bool _isChecking;

    /// <summary>Overlay zeigen, solange iperf3 fehlt oder der Hinweis offen ist.</summary>
    public bool OverlayVisible => Status switch
    {
        null => false,
        { State: IperfState.Ready } => false,
        { State: IperfState.Outdated } => !WarningAcknowledged,
        _ => true,
    };

    /// <summary>Bei alter Version darf trotzdem weitergearbeitet werden.</summary>
    public bool CanContinue => Status?.State == IperfState.Outdated;

    public bool ShowInstallHint => Status is { Usable: false } or { State: IperfState.Outdated };

    public string Title => IsChecking ? L["StartSuche"] : Status?.State switch
    {
        IperfState.Outdated => L["StartVeraltetTitel"],
        IperfState.InvalidPath => L["StartPfadTitel"],
        IperfState.NotFound => L["StartFehltTitel"],
        _ => "",
    };

    public string Text => IsChecking ? "" : Status switch
    {
        { State: IperfState.Outdated, Version: var v } =>
            L.T("StartVeraltetText", v, IperfVersion.Recommended),
        { State: IperfState.InvalidPath } => L["StartPfadText"],
        { State: IperfState.NotFound } => L["StartFehltText"],
        _ => "",
    };

    /// <summary>Installationsbefehle für das runningProcesses Betriebssystem.</summary>
    public string InstallHint => umgebung.Platform switch
    {
        Platform.Windows => "Chocolatey:  choco install iperf3\nScoop:  scoop install iperf3",
        Platform.MacOS => "Homebrew:  brew install iperf3",
        _ => "Debian/Ubuntu:  sudo apt install iperf3\nFedora:  sudo dnf install iperf3\nArch:  sudo pacman -S iperf3",
    };

    /// <summary>OptionsSummary für die Statuszeile des Hauptfensters.</summary>
    public string StatusLine => Status is { Usable: true } s ? $"iperf3 {s.Version} · {s.Path}" : L["StatusNichtVerfuegbar"];

    /// <summary>Sucht iperf3 (beim Start und über „Erneut prüfen“).</summary>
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

    /// <summary>Lässt den Nutzer das Executable wählen und übernimmt es, wenn es iperf3 ist.</summary>
    [RelayCommand]
    private async Task ChoosePathAsync()
    {
        var path = await filePicker.ChooseIperfAsync();
        if (path is null)
            return;

        Status = await locator.AcceptPathAsync(path);
        WarningAcknowledged = AlreadyAcknowledged(Status);
    }

    /// <summary>Hinweis zur alten Version schließen und mit eingeschränkten Funktionen weiterarbeiten.</summary>
    [RelayCommand]
    private void Continue()
    {
        WarningAcknowledged = true;
        settings.Settings.AcknowledgedOldVersion = Status?.Version?.ToString();
        settings.Save();
    }

    /// <summary>Wurde der Hinweis für genau diese Version schon einmal bestätigt?</summary>
    private bool AlreadyAcknowledged(IperfStatus status) =>
        status is { State: IperfState.Outdated, Version: { } v } &&
        settings.Settings.AcknowledgedOldVersion == v.ToString();
}
