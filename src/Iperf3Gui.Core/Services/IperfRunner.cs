using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Iperf3Gui.Core.Services;

/// <summary>One output line from an iperf3 process.</summary>
public sealed record OutputLine(string Text, bool IsStandardError);

/// <summary>Launch iperf3 as a child process and stream its output.</summary>
public interface IIperfRunner
{
    /// <summary>Return output lines while the process runs. Cancellation via <paramref name="ct"/> terminates it; the exit code is available in <see cref="LastExitCode"/>.</summary>
    IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> arguments, CancellationToken ct = default);

    int? LastExitCode { get; }
}

public sealed class IperfRunner : IIperfRunner
{
    // Track child processes so application exit can terminate them.
    private static readonly HashSet<Process> RunningProcesses = [];

    public int? LastExitCode { get; private set; }

    /// <summary>Number of currently running iperf3 processes.</summary>
    public static int RunningCount { get { lock (RunningProcesses) return RunningProcesses.Count; } }

    /// <summary>Terminate every tracked iperf3 process, such as on application exit.</summary>
    public static void StopAll()
    {
        Process[] processes;
        lock (RunningProcesses) processes = [.. RunningProcesses];
        foreach (var p in processes)
            Terminate(p);
    }

    public async IAsyncEnumerable<OutputLine> RunAsync(
        string executable, IReadOnlyList<string> arguments, [EnumeratorCancellation] CancellationToken ct = default)
    {
        LastExitCode = null;
        var start = new ProcessStartInfo(executable)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in arguments)
            start.ArgumentList.Add(a);

        using var process = new Process { StartInfo = start, EnableRaisingEvents = true };

        // Use one channel for stdout and stderr so their arrival order is maintained.
        var channel = Channel.CreateUnbounded<OutputLine>(new UnboundedChannelOptions { SingleReader = true });
        var openStreams = 2;
        void CloseChannel() { if (Interlocked.Decrement(ref openStreams) == 0) channel.Writer.TryComplete(); }

        process.OutputDataReceived += (_, e) => { if (e.Data is null) CloseChannel(); else channel.Writer.TryWrite(new(e.Data, false)); };
        process.ErrorDataReceived += (_, e) => { if (e.Data is null) CloseChannel(); else channel.Writer.TryWrite(new(e.Data, true)); };

        process.Start();
        lock (RunningProcesses) RunningProcesses.Add(process);
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();

        // Cancellation kills the process tree and closes both output streams.
        await using var registration = ct.Register(() => Terminate(process));
        try
        {
            await foreach (var parseLine in channel.Reader.ReadAllAsync(CancellationToken.None))
                yield return parseLine;

            await process.WaitForExitAsync(CancellationToken.None);
            LastExitCode = process.ExitCode;
        }
        finally
        {
            // Terminate the child process even if enumeration stops early.
            Terminate(process);
            lock (RunningProcesses) RunningProcesses.Remove(process);
        }

        ct.ThrowIfCancellationRequested();
    }

    private static void Terminate(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // The process has already exited.
        }
    }
}
