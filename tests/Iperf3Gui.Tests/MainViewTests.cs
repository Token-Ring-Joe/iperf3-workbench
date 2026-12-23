using TestResult = Iperf3Gui.Core.Models.TestResult;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Styling;
using Avalonia.Headless.XUnit;
using Iperf3Gui.Core.Models;
using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

public class MainViewTests
{
    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/local/bin/iperf3", new IperfVersion(3, 22, 1));

    private static MainViewModel Vm(Iperf3Gui.Views.MainWindow f) => (MainViewModel)f.DataContext!;

    /// <summary>Startet den Test über den Knopf und wartet, bis er durch ist.</summary>
    private static async Task StartAndWait(MainViewModel vm)
    {
        vm.Live.StartStopCommand.Execute(null);
        for (var i = 0; i < 200 && (vm.Live.IsRunning || vm.Live.StatusText == "Bereit"); i++)
        {
            await Task.Delay(10);
            TestHelper.Render(1);
        }

        // Chart-Animationen (Echtzeit) auslaufen lassen, damit Screenshots den Endzustand zeigen
        for (var i = 0; i < 60; i++)
        {
            await Task.Delay(20);
            TestHelper.Render(1);
        }
    }

    [AvaloniaFact]
    public void Start_erst_mit_Host_moeglich()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = s;
        var vm = Vm(f);

        vm.Config.Host = "";
        Assert.False(vm.Live.StartStopCommand.CanExecute(null));
        vm.Config.Host = "192.0.2.1";
        Assert.True(vm.Live.StartStopCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void Ohne_iperf3_kein_Start()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(new IperfStatus(IperfState.NotFound)));
        using var _ = s;
        Vm(f).Config.Host = "h";
        Assert.False(Vm(f).Live.StartStopCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task Bidir_Lauf_fuellt_beide_Kurven_und_Kennzahlen()
    {
        var settings = new FakeSettings();
        var runner = new FileRunner("3.22.1/tcp-bidir.jsonl");
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings, runner: runner);
        using var _ = s;
        var vm = Vm(f);
        vm.Config.Host = "192.0.2.1";
        vm.Config.Duration = 3;
        vm.Config.Bidirectional = true;

        await StartAndWait(vm);

        Assert.Contains("--bidir", runner.Argumente!);
        Assert.Equal(3, vm.Live.SendPoints.Count);
        Assert.Equal(3, vm.Live.ReceivePoints.Count);
        // Letzter ParsePoint liegt innerhalb der X-Achse (0 bis Duration)
        Assert.Equal(3d, vm.Live.ReceivePoints[^1].X);
        Assert.True(vm.Live.ShowSend && vm.Live.ShowReceive);
        Assert.Equal("57", vm.Live.Retransmits);
        Assert.StartsWith("Fertig", vm.Live.StatusText);
        Assert.False(vm.Live.IsError);
        Assert.Equal(100, vm.Live.Progress);

        // Eingaben wurden für den nächsten Start saved
        Assert.Equal("192.0.2.1", settings.Settings.LastConfiguration?.Host);
        Assert.True(settings.Settings.LastConfiguration?.Bidirectional);

        using var frame = f.CaptureRenderedFrame()!;
        Screenshot.Save(frame, "hauptansicht-bidir.png");
    }

    [AvaloniaFact]
    public async Task Parallel_Lauf_zeigt_Streams_per_Schalter()
    {
        var settings = new FakeSettings();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings, runner: new FileRunner("3.22.1/tcp-parallel.jsonl"));
        using var _ = s;
        var vm = Vm(f);
        try
        {
            vm.ThemeDark = true;
            vm.Config.Host = "192.0.2.1";
            vm.Config.Duration = 3;
            vm.Config.Streams = 2;

            await StartAndWait(vm);

            // Standard: nur die Summe, Schalter sichtbar
            Assert.True(vm.Live.HasStreams);
            Assert.True(f.StreamsSchalter.IsVisible);
            Assert.Equal(2, vm.Live.Series.Count);

            // Echter Mausklick auf den Schalter blendet je Stream eine CreateLine ein und wird gemerkt
            var mitte = f.StreamsSchalter.TranslatePoint(new Point(10, f.StreamsSchalter.Bounds.Height / 2), f)!.Value;
            f.MouseDown(mitte, Avalonia.Input.MouseButton.Left);
            f.MouseUp(mitte, Avalonia.Input.MouseButton.Left);
            TestHelper.Render();
            Assert.True(vm.Live.ShowStreams);
            Assert.True(settings.Settings.ShowStreams);
            Assert.Equal(4, vm.Live.Series.Count);
            Assert.Equal(["↑ Stream 1", "↑ Stream 2"], vm.Live.Series.Skip(2).Select(x => x.Name));

            for (var i = 0; i < 40; i++)
            {
                await Task.Delay(20);
                TestHelper.Render(1);
            }
            using var frame = f.CaptureRenderedFrame()!;
            Screenshot.Save(frame, "hauptansicht-streams-dark.png");

            // Neuer Lauf mit einem Stream: Schalter verschwindet, keine Einzellinien
            vm.Live.Display(new TestResult { Configuration = new TestConfig { DurationSeconds = 1 }, Points = [new Measurement(1, 1e6)] });
            Assert.False(vm.Live.HasStreams);
            Assert.Equal(2, vm.Live.Series.Count);
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [AvaloniaFact]
    public void Zu_viele_Streams_zeigen_nur_die_Summe()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = s;
        var vm = Vm(f);
        vm.Live.ShowStreams = true;
        var values = Enumerable.Repeat(1e6, LiveViewModel.MaxStreamLines + 1).ToList();
        vm.Live.Display(new TestResult { Configuration = new TestConfig { DurationSeconds = 1 }, Points = [new Measurement(1, 9e6) { StreamBits = values }] });

        Assert.False(vm.Live.HasStreams);
        Assert.Equal(2, vm.Live.Series.Count);
    }

    [AvaloniaFact]
    public void Hinweis_bei_mehr_Streams_als_Einzellinien()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = s;
        var vm = Vm(f);

        vm.Config.Streams = LiveViewModel.MaxStreamLines;
        TestHelper.Render();
        Assert.False(f.AggregateOnlyHint.IsVisible);

        vm.Config.Streams = LiveViewModel.MaxStreamLines + 1;
        TestHelper.Render();
        Assert.True(f.AggregateOnlyHint.IsVisible);
        Assert.Contains(LiveViewModel.MaxStreamLines.ToString(), f.AggregateOnlyHint.Text);
        using var frame = f.CaptureRenderedFrame()!;
        Screenshot.Save(frame, "hinweis-nur-summe.png");
    }

    [AvaloniaFact]
    public async Task Udp_Reverse_zeigt_Jitter_und_Verlust()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: new FileRunner("3.22.1/udp-reverse.jsonl"));
        using var _ = s;
        var vm = Vm(f);
        vm.Config.Host = "192.0.2.1";
        vm.Config.Duration = 3;
        vm.Config.IsUdp = true;
        vm.Config.Reverse = true;

        await StartAndWait(vm);

        Assert.False(vm.Live.ShowSend);
        Assert.Equal(3, vm.Live.ReceivePoints.Count);
        Assert.NotNull(vm.Live.Jitter);
        Assert.Contains("ms", vm.Live.Jitter);
        Assert.Contains("%", vm.Live.Loss);
        Assert.Null(vm.Live.Retransmits);

        using var frame = f.CaptureRenderedFrame()!;
        Screenshot.Save(frame, "hauptansicht-udp-reverse.png");
    }

    [AvaloniaFact]
    public async Task Stopp_beendet_laufenden_Test()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: new FileRunner("3.22.1/tcp.jsonl") { Wait = true });
        using var _ = s;
        var vm = Vm(f);
        vm.Config.Host = "192.0.2.1";

        vm.Live.StartStopCommand.Execute(null);
        TestHelper.Render();
        Assert.True(vm.Live.IsRunning);
        Assert.Equal("Stopp", vm.Live.StartStopText);
        Assert.False(vm.Config.IsEditable);

        vm.Live.StartStopCommand.Execute(null);
        for (var i = 0; i < 100 && vm.Live.IsRunning; i++) { await Task.Delay(10); TestHelper.Render(1); }

        Assert.False(vm.Live.IsRunning);
        Assert.Equal("Gestoppt.", vm.Live.StatusText);
        Assert.False(vm.Live.IsError);
        Assert.True(vm.Config.IsEditable);
    }

    [AvaloniaFact]
    public void Reverse_und_Bidir_schliessen_sich_aus()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready));
        using var _ = s;
        var c = Vm(f).Config;

        c.Reverse = true;
        c.Bidirectional = true;
        Assert.False(c.Reverse);
        c.Reverse = true;
        Assert.False(c.Bidirectional);
    }

    [AvaloniaFact]
    public void Alte_Version_ohne_Bidir()
    {
        var alt = new IperfStatus(IperfState.Outdated, "/usr/bin/iperf3", new IperfVersion(3, 6, 0));
        var (f, s) = TestHelper.WindowWith(new FakeLocator(alt));
        using var _ = s;
        Assert.False(Vm(f).Config.BidirAvailable);
    }

    [AvaloniaFact]
    public void Letzte_Einstellungen_werden_wiederhergestellt()
    {
        var settings = new FakeSettings();
        settings.Settings.LastConfiguration = new TestConfig { Host = "192.0.2.1", DurationSeconds = 30, Protocol = Protocol.Udp };
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings);
        using var _ = s;
        var c = Vm(f).Config;

        Assert.Equal("192.0.2.1", c.Host);
        Assert.Equal(30, c.Duration);
        Assert.True(c.IsUdp);
        Assert.Equal("192.0.2.1", f.HostEingabe.Text);
    }

    [AvaloniaFact]
    public async Task Dunkles_Theme_mit_Erweitert()
    {
        Application.Current!.RequestedThemeVariant = ThemeVariant.Dark;
        try
        {
            var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: new FileRunner("3.22.1/tcp-bidir.jsonl"));
            using var _ = s;
            var vm = Vm(f);
            vm.Config.Host = "192.0.2.1";
            vm.Config.Duration = 3;
            vm.Config.Bidirectional = true;
            f.ErweitertKnopf.IsChecked = true;

            await StartAndWait(vm);

            Assert.Equal(ThemeVariant.Dark, f.ActualThemeVariant);
            using var frame = f.CaptureRenderedFrame()!;
            Screenshot.Save(frame, "hauptansicht-dark.png");
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [AvaloniaFact]
    public async Task Kachel_zeigt_Tooltip()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: new FileRunner("3.22.1/tcp-bidir.jsonl"));
        using var _ = s;
        var vm = Vm(f);
        vm.Config.Host = "192.0.2.1";
        vm.Config.Duration = 3;
        vm.Config.Bidirectional = true;
        await StartAndWait(vm);

        // Tooltip der Retransmit-Kachel öffnen und Inhalt prüfen
        ToolTip.SetIsOpen(f.RetransmitKachel, true);
        TestHelper.Render();
        Assert.True(ToolTip.GetIsOpen(f.RetransmitKachel));
        Assert.Equal(PlacementMode.Pointer, ToolTip.GetPlacement(f.RetransmitKachel));
        var tipp = Assert.IsType<StackPanel>(ToolTip.GetTip(f.RetransmitKachel));
        Assert.Contains(tipp.Children.OfType<TextBlock>(), t => t.Text == "Retransmits");

        // Tooltip liegt headless in einem eigenen Popup-TopLevel: separat abbilden
        var popup = TopLevel.GetTopLevel(tipp)!;
        using var bild = popup.CaptureRenderedFrame()!;
        Screenshot.Save(bild, "tooltip-retransmits.png");
    }
}
