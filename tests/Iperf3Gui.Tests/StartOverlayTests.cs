using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Iperf3Gui.Core.Models;
using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

public class StartOverlayTests
{
    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/bin/iperf3", new IperfVersion(3, 22, 1));
    private static readonly IperfStatus Outdated = new(IperfState.Outdated, "/usr/bin/iperf3", new IperfVersion(3, 16, 0));

    [AvaloniaFact]
    public void ReadyHidesOverlayAndShowsVersion()
    {
        var (window, services) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = services;

        Assert.False(window.Overlay.IsVisible);
        Assert.Equal("iperf3 3.22.1 · /usr/bin/iperf3", window.StatusText.Text);
    }

    [AvaloniaFact]
    public void MissingExecutableShowsInstallationOverlay()
    {
        var (window, services) = TestHelper.WindowWith(new FakeLocator(new IperfStatus(IperfState.NotFound)));
        using var _ = services;

        Assert.True(window.Overlay.IsVisible);
        var vm = (StartViewModel)window.Overlay.DataContext!;
        Assert.Equal("iperf3 nicht gefunden", vm.Title);
        Assert.Contains("apt install iperf3", vm.InstallHint);
        Assert.False(vm.CanContinue);

        using var frame = window.CaptureRenderedFrame()!;
        Screenshot.Save(frame, "overlay-nicht-gefunden.png");
    }

    [AvaloniaFact]
    public void InvalidPathHasDistinctTitle()
    {
        var (window, services) = TestHelper.WindowWith(new FakeLocator(new IperfStatus(IperfState.InvalidPath)));
        using var _ = services;

        Assert.True(window.Overlay.IsVisible);
        Assert.Equal("iperf3-Pfad ungültig", ((StartViewModel)window.Overlay.DataContext!).Title);
    }

    [AvaloniaFact]
    public void OutdatedWarningCanBeDismissed()
    {
        var (window, services) = TestHelper.WindowWith(new FakeLocator(Outdated));
        using var _ = services;
        var vm = (StartViewModel)window.Overlay.DataContext!;

        Assert.True(window.Overlay.IsVisible);
        Assert.True(vm.CanContinue);
        Assert.Contains("3.17", vm.Text);
        using (var frame = window.CaptureRenderedFrame()!)
            Screenshot.Save(frame, "overlay-outdated.png");

        vm.ContinueCommand.Execute(null);
        TestHelper.Render();

        Assert.False(window.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public void ChoosingIperfClosesOverlay()
    {
        var locator = new FakeLocator(new IperfStatus(IperfState.NotFound)) { NachAuswahl = Ready };
        var (window, services) = TestHelper.WindowWith(locator, auswahl: "/opt/iperf3");
        using var _ = services;
        var vm = (StartViewModel)window.Overlay.DataContext!;

        vm.ChoosePathCommand.Execute(null);
        TestHelper.Render();

        Assert.False(window.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public void AcknowledgementSurvivesRestart()
    {
        var settings = new FakeSettings();
        var (window, services) = TestHelper.WindowWith(new FakeLocator(Outdated), settings: settings);
        ((StartViewModel)window.Overlay.DataContext!).ContinueCommand.Execute(null);
        services.Dispose();

        Assert.Equal("3.16", settings.Settings.AcknowledgedOldVersion);
        Assert.Equal(1, settings.Saved);

        // Zweiter Start mit denselben Settings: kein Hinweis mehr
        var (fenster2, services2) = TestHelper.WindowWith(new FakeLocator(Outdated), settings: settings);
        using var _ = services2;
        Assert.False(fenster2.Overlay.IsVisible);
    }

    [AvaloniaFact]
    public void DifferentOldVersionShowsWarningAgain()
    {
        var settings = new FakeSettings();
        settings.Settings.AcknowledgedOldVersion = "3.9";
        var (window, services) = TestHelper.WindowWith(new FakeLocator(Outdated), settings: settings);
        using var _ = services;

        Assert.True(window.Overlay.IsVisible);
    }
}
