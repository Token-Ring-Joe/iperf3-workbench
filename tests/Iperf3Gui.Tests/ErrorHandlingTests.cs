using Avalonia.Headless.XUnit;
using Iperf3Gui.Core.Models;
using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

/// <summary>Jeder Fehlerfall zeigt die passende kurze Message (M5).</summary>
public class ErrorHandlingTests
{
    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/local/bin/iperf3", new IperfVersion(3, 22, 1));

    /// <summary>Startet einen Test und wartet, bis er beendet ist.</summary>
    private static async Task<MainViewModel> Run(FileRunner runner, Action<MainViewModel>? vorher = null)
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: runner);
        var vm = (MainViewModel)f.DataContext!;
        vm.Config.Host = "192.0.2.1";
        vm.Config.Duration = 3;
        vm.Live.RetryDelaySeconds = 0; // kein echter Countdown im Test
        vorher?.Invoke(vm);

        vm.Live.StartStopCommand.Execute(null);
        for (var i = 0; i < 300 && (vm.Live.IsRunning || vm.Live.StatusText == "Bereit"); i++)
        {
            await Task.Delay(10);
            TestHelper.Render(1);
        }
        s.Dispose();
        return vm;
    }

    [AvaloniaTheory]
    [InlineData("3.22.1/fehler-nicht-erreichbar.jsonl", "Server nicht erreichbar.")]
    [InlineData("konstruiert/fehler-host-unbekannt.jsonl", "Host unbekannt.")]
    [InlineData("konstruiert/fehler-zeitueberschreitung.jsonl", "Server antwortet nicht.")]
    [InlineData("konstruiert/fehler-abbruch.jsonl", "Verbindung abgebrochen.")]
    public async Task Fehler_zeigt_kurze_Meldung(string filePath, string message)
    {
        var vm = await Run(new FileRunner(filePath));
        Assert.True(vm.Live.IsError);
        Assert.Equal(message, vm.Live.StatusText);
        Assert.False(vm.Live.IsRunning);
        Assert.True(vm.Config.IsEditable);
    }

    [AvaloniaFact]
    public async Task Abbruch_behaelt_bisherige_Messwerte()
    {
        var vm = await Run(new FileRunner("konstruiert/fehler-abbruch.jsonl"));
        Assert.Equal(2, vm.Live.SendPoints.Count);
    }

    [AvaloniaFact]
    public async Task Server_belegt_versucht_erneut_und_laeuft_dann()
    {
        var runner = new FileRunner("3.22.1/fehler-belegt.jsonl", "3.22.1/fehler-belegt.jsonl", "3.22.1/tcp.jsonl");
        var vm = await Run(runner);

        Assert.Equal(3, runner.Aufrufe);
        Assert.StartsWith("Fertig", vm.Live.StatusText);
        Assert.False(vm.Live.IsError);
    }

    [AvaloniaFact]
    public async Task Server_belegt_gibt_nach_drei_Versuchen_auf()
    {
        var runner = new FileRunner("3.22.1/fehler-belegt.jsonl");
        var vm = await Run(runner);

        Assert.Equal(1 + LiveViewModel.MaxRetries, runner.Aufrufe);
        Assert.True(vm.Live.IsError);
        Assert.Equal("Server belegt. Später erneut versuchen.", vm.Live.StatusText);
    }

    [AvaloniaFact]
    public async Task Stopp_waehrend_Countdown_bricht_ab()
    {
        var runner = new FileRunner("3.22.1/fehler-belegt.jsonl");
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: runner);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        vm.Config.Host = "192.0.2.1";
        vm.Live.RetryDelaySeconds = 30;

        vm.Live.StartStopCommand.Execute(null);
        for (var i = 0; i < 200 && !vm.Live.StatusText.StartsWith("Server belegt ·"); i++)
        {
            await Task.Delay(10);
            TestHelper.Render(1);
        }
        Assert.Equal("Server belegt · neuer Versuch in 30 s (1/3)", vm.Live.StatusText);

        vm.Live.StartStopCommand.Execute(null); // Stopp
        for (var i = 0; i < 200 && vm.Live.IsRunning; i++)
        {
            await Task.Delay(10);
            TestHelper.Render(1);
        }

        Assert.False(vm.Live.IsRunning);
        Assert.Equal("Gestoppt.", vm.Live.StatusText);
        Assert.Equal(1, runner.Aufrufe);
    }
}
