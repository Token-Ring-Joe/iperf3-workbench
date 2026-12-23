using System.Runtime.CompilerServices;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public class IperfTestServiceTests
{
    /// <summary>Spielt eine Testdatei als Prozessausgabe ab.</summary>
    private sealed class FileRunner(string filePath, string[]? stderr = null, int exitCode = 0) : IIperfRunner
    {
        public IReadOnlyList<string>? Argumente { get; private set; }
        public int? LastExitCode { get; private set; }

        public async IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> argumente, [EnumeratorCancellation] CancellationToken ct = default)
        {
            Argumente = argumente;
            foreach (var z in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Testdaten", filePath)))
            {
                ct.ThrowIfCancellationRequested();
                await Task.Yield();
                yield return new OutputLine(z, false);
            }
            foreach (var z in stderr ?? [])
                yield return new OutputLine(z, true);
            LastExitCode = exitCode;
        }
    }

    private static async Task<List<IperfEvent>> Collect(IIperfRunner runner, IperfVersion v, TestConfig c, CancellationToken ct)
    {
        var liste = new List<IperfEvent>();
        await foreach (var e in new IperfTestService(runner).StartAsync("/usr/local/bin/iperf3", v, c, ct))
            liste.Add(e);
        return liste;
    }

    [Fact]
    public async Task Kompletter_Lauf_mit_json_stream()
    {
        var runner = new FileRunner("3.22.1/tcp.jsonl");
        var e = await Collect(runner, new IperfVersion(3, 22, 1), new TestConfig { Host = "h", DurationSeconds = 3 }, TestContext.Current.CancellationToken);

        Assert.Contains("--json-stream", runner.Argumente!);
        Assert.IsType<ConnectedEvent>(e[0]);
        Assert.Equal(3, e.OfType<IntervalEvent>().Count());
        Assert.IsType<CompletedEvent>(e[^1]);
    }

    [Fact]
    public async Task Fehler_wird_letztes_Ereignis()
    {
        var e = await Collect(new FileRunner("3.22.1/fehler-belegt.jsonl"), new IperfVersion(3, 22, 1), new TestConfig { Host = "h" }, TestContext.Current.CancellationToken);
        Assert.Equal(ErrorKind.ServerBusy, Assert.IsType<ErrorEvent>(Assert.Single(e)).Kind);
    }

    [Fact]
    public async Task Textmodus_Fehler_auf_stderr()
    {
        var e = await Collect(new StderrRunner("iperf3: error - unable to connect to server: Connection refused"),
            new IperfVersion(3, 16, 0), new TestConfig { Host = "h" }, TestContext.Current.CancellationToken);
        Assert.Equal(ErrorKind.Unreachable, Assert.IsType<ErrorEvent>(Assert.Single(e)).Kind);
    }

    [Fact]
    public async Task Ungueltige_Konfiguration_startet_keinen_Prozess()
    {
        var runner = new FileRunner("3.22.1/tcp.jsonl");
        var e = await Collect(runner, new IperfVersion(3, 22, 1), new TestConfig { Host = "" }, TestContext.Current.CancellationToken);
        Assert.Null(runner.Argumente);
        Assert.IsType<ErrorEvent>(Assert.Single(e));
    }

    [Fact]
    public async Task Stopp_meldet_Gestoppt()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var liste = new List<IperfEvent>();
        await foreach (var ev in new IperfTestService(new FileRunner("3.22.1/tcp.jsonl"))
            .StartAsync("x", new IperfVersion(3, 22, 1), new TestConfig { Host = "h" }, cts.Token))
        {
            liste.Add(ev);
            if (ev is IntervalEvent) cts.Cancel();
        }

        Assert.Equal(ErrorKind.Stopped, Assert.IsType<ErrorEvent>(liste[^1]).Kind);
    }

    /// <summary>Prozess, der nur eine Fehlerzeile auf stderr schreibt (wie iperf3 im Textmodus).</summary>
    private sealed class StderrRunner(string parseLine) : IIperfRunner
    {
        public int? LastExitCode => 1;
        public async IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> argumente, [EnumeratorCancellation] CancellationToken ct = default)
        {
            await Task.Yield();
            yield return new OutputLine(parseLine, true);
        }
    }

    /// <summary>Liefert die angegebenen Zeilen und hängt danach, bis abgebrochen wird.</summary>
    private sealed class HangingRunner(params string[] zeilen) : IIperfRunner
    {
        public bool Abgebrochen { get; private set; }
        public int? LastExitCode => null;

        public async IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> argumente, [EnumeratorCancellation] CancellationToken ct = default)
        {
            foreach (var z in zeilen)
                yield return new OutputLine(z, false);
            try { await Task.Delay(Timeout.Infinite, ct); }
            finally { Abgebrochen = true; }
        }
    }

    [Fact]
    public async Task Stille_Verbindung_meldet_Zeitueberschreitung()
    {
        var start = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Testdaten", "3.22.1/tcp.jsonl")).First();
        var runner = new HangingRunner(start);
        var liste = new List<IperfEvent>();
        await foreach (var e in new IperfTestService(runner, TimeSpan.FromMilliseconds(200))
                           .StartAsync("/x/iperf3", new IperfVersion(3, 22, 1), new TestConfig { Host = "h" }, TestContext.Current.CancellationToken))
            liste.Add(e);

        Assert.IsType<ConnectedEvent>(liste[0]);
        Assert.Equal(ErrorKind.Timeout, Assert.IsType<ErrorEvent>(liste[^1]).Kind);
        Assert.True(runner.Abgebrochen); // Prozess wurde beendet
    }

    [Fact]
    public async Task Nutzerstopp_bleibt_Gestoppt_trotz_Waechter()
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(100);
        var liste = new List<IperfEvent>();
        await foreach (var e in new IperfTestService(new HangingRunner(), TimeSpan.FromSeconds(30))
                           .StartAsync("/x/iperf3", new IperfVersion(3, 22, 1), new TestConfig { Host = "h" }, cts.Token))
            liste.Add(e);

        Assert.Equal(ErrorKind.Stopped, Assert.IsType<ErrorEvent>(Assert.Single(liste)).Kind);
    }
}
