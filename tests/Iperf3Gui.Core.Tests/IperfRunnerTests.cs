using System.Diagnostics;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

[Collection("Iperf process lifecycle")]
public class IperfRunnerTests
{
    // Kleine Shell-Befehle statt iperf3, damit der Test überall läuft
    private static (string Executable, string[] Args) Shell(string unix, string windows) =>
        OperatingSystem.IsWindows() ? ("cmd", ["/c", windows]) : ("sh", ["-c", unix]);

    [Fact]
    public async Task Liest_stdout_und_stderr_zeilenweise()
    {
        var runner = new IperfRunner();
        var (p, a) = Shell("echo eins; echo zwei; echo fehler 1>&2; exit 3", "echo eins& echo zwei& echo fehler 1>&2& exit /b 3");

        var zeilen = new List<OutputLine>();
        await foreach (var z in runner.RunAsync(p, a, TestContext.Current.CancellationToken))
            zeilen.Add(z);

        Assert.Equal(["eins", "zwei"], zeilen.Where(z => !z.IsStandardError).Select(z => z.Text.Trim()));
        Assert.Equal("fehler", Assert.Single(zeilen, z => z.IsStandardError).Text.Trim());
        Assert.Equal(3, runner.LastExitCode);
    }

    [Fact]
    public async Task Abbruch_beendet_Prozess_sofort()
    {
        var runner = new IperfRunner();
        var (p, a) = Shell("echo start; sleep 30", "echo start& ping -n 30 127.0.0.1 >nul");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var uhr = Stopwatch.StartNew();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            await foreach (var z in runner.RunAsync(p, a, cts.Token))
                if (z.Text.Trim() == "start")
                    cts.Cancel();
        });

        Assert.True(uhr.Elapsed < TimeSpan.FromSeconds(10), $"Disconnected dauerte {uhr.Elapsed}");
    }

    [Fact]
    public async Task AlleBeenden_raeumt_laufende_Prozesse_auf()
    {
        var runner = new IperfRunner();
        var (p, a) = Shell("echo start; sleep 30", "echo start& ping -n 30 127.0.0.1 >nul");
        var uhr = Stopwatch.StartNew();
        var zeilen = 0;

        await foreach (var z in runner.RunAsync(p, a, TestContext.Current.CancellationToken))
        {
            zeilen++;
            Assert.True(IperfRunner.RunningCount >= 1);
            IperfRunner.StopAll(); // wie beim Schließen der App
        }

        Assert.Equal(1, zeilen);
        Assert.True(uhr.Elapsed < TimeSpan.FromSeconds(10));
        Assert.NotEqual(0, runner.LastExitCode);
    }
}
