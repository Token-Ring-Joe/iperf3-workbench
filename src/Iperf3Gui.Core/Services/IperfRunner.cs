using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Iperf3Gui.Core.Services;

/// <summary>Eine Ausgabezeile des iperf3-Prozesses.</summary>
public sealed record OutputLine(string Text, bool IsStandardError);

/// <summary>Startet iperf3 als Kindprozess und liefert dessen Ausgabe zeilenweise.</summary>
public interface IIperfRunner
{
    /// <summary>
    /// Liefert stdout- und stderr-Zeilen, solange der Prozess läuft. Beim Disconnected über
    /// <paramref name="ct"/> wird der Prozess beendet. Exit-Code steht danach in <see cref="LastExitCode"/>.
    /// </summary>
    IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> argumente, CancellationToken ct = default);

    int? LastExitCode { get; }
}

public sealed class IperfRunner : IIperfRunner
{
    // Alle laufenden iperf3-Prozesse, damit sie beim Terminate der App nicht übrig bleiben
    private static readonly HashSet<Process> RunningProcesses = [];

    public int? LastExitCode { get; private set; }

    /// <summary>Anzahl der gerade laufenden iperf3-Prozesse.</summary>
    public static int RunningCount { get { lock (RunningProcesses) return RunningProcesses.Count; } }

    /// <summary>Beendet alle laufenden iperf3-Prozesse (z. B. beim Schließen der App).</summary>
    public static void StopAll()
    {
        Process[] liste;
        lock (RunningProcesses) liste = [.. RunningProcesses];
        foreach (var p in liste)
            Terminate(p);
    }

    public async IAsyncEnumerable<OutputLine> RunAsync(
        string executable, IReadOnlyList<string> argumente, [EnumeratorCancellation] CancellationToken ct = default)
    {
        LastExitCode = null;
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in argumente)
            start.ArgumentList.Add(a);

        using var prozess = new Process { StartInfo = start, EnableRaisingEvents = true };

        // Beide Kanäle in eine Warteschlange, damit die Reihenfolge erhalten bleibt
        var kanal = Channel.CreateUnbounded<OutputLine>(new UnboundedChannelOptions { SingleReader = true });
        var offen = 2;
        void Schliessen() { if (Interlocked.Decrement(ref offen) == 0) kanal.Writer.TryComplete(); }

        prozess.OutputDataReceived += (_, e) => { if (e.Data is null) Schliessen(); else kanal.Writer.TryWrite(new(e.Data, false)); };
        prozess.ErrorDataReceived += (_, e) => { if (e.Data is null) Schliessen(); else kanal.Writer.TryWrite(new(e.Data, true)); };

        prozess.Start();
        lock (RunningProcesses) RunningProcesses.Add(prozess);
        prozess.BeginOutputReadLine();
        prozess.BeginErrorReadLine();

        // Disconnected: Prozess (samt Kindern) terminate; die Kanäle schließen sich danach von selbst
        await using var registrierung = ct.Register(() => Terminate(prozess));
        try
        {
            await foreach (var parseLine in kanal.Reader.ReadAllAsync(CancellationToken.None))
                yield return parseLine;

            await prozess.WaitForExitAsync(CancellationToken.None);
            LastExitCode = prozess.ExitCode;
        }
        finally
        {
            // Auch wenn der Aufrufer die Schleife vorzeitig verlässt: kein verwaister Prozess
            Terminate(prozess);
            lock (RunningProcesses) RunningProcesses.Remove(prozess);
        }

        ct.ThrowIfCancellationRequested();
    }

    private static void Terminate(Process prozess)
    {
        try
        {
            if (!prozess.HasExited)
                prozess.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // Prozess war schon beendet
        }
    }
}
