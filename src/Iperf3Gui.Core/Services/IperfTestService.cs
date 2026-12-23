using System.Runtime.CompilerServices;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Build arguments, launch iperf3 and parse the resulting test events.</summary>
public interface IIperfTestService
{
    /// <summary>Return events through completion or an <see cref="ErrorEvent"/>, including cancellation.</summary>
    IAsyncEnumerable<IperfEvent> StartAsync(string iperfPath, IperfVersion version, TestConfig config, CancellationToken ct = default);
}

/// <param name="runner">Launches the iperf3 process.</param>
/// <param name="silenceTimeout">Terminate an unresponsive process and report a timeout. Default is 15 seconds.</param>
public sealed class IperfTestService(IIperfRunner runner, TimeSpan? silenceTimeout = null) : IIperfTestService
{
    public static readonly TimeSpan DefaultSilenceTimeout = TimeSpan.FromSeconds(15);
    private readonly TimeSpan _silence = silenceTimeout ?? DefaultSilenceTimeout;

    public async IAsyncEnumerable<IperfEvent> StartAsync(
        string iperfPath, IperfVersion version, TestConfig config, [EnumeratorCancellation] CancellationToken ct = default)
    {
        var issues = IperfArguments.Validate(config, version);
        if (issues.Count > 0)
        {
            yield return new ErrorEvent(ErrorKind.Other, string.Join(" ", issues.Select(f => f.Key)));
            yield break;
        }

        var parser = IperfParser.Create(version.SupportsJsonStream);
        var args = IperfArguments.Create(config, version);
        var stderr = new List<string>();
        IperfEvent? terminal = null;

        // Restart the silence watchdog whenever a line arrives.
        using var watchdog = CancellationTokenSource.CreateLinkedTokenSource(ct);
        watchdog.CancelAfter(_silence);

        // Return a Stopped event on cancellation.
        await using var lines = runner.RunAsync(iperfPath, args, watchdog.Token).GetAsyncEnumerator(CancellationToken.None);
        while (true)
        {
            bool hasNext;
            try { hasNext = await lines.MoveNextAsync(); }
            catch (OperationCanceledException) { hasNext = false; }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
            {
                terminal = new ErrorEvent(ErrorKind.Other, error.Message);
                hasNext = false;
            }
            if (!hasNext) break;

            var parseLine = lines.Current;
            watchdog.CancelAfter(_silence);
            if (parseLine.IsStandardError)
            {
                stderr.Add(parseLine.Text);
                continue;
            }

            var item = parser.ParseLine(parseLine.Text);
            if (item is CompletedEvent or ErrorEvent)
                terminal ??= item; // Retain the first terminal event.
            else if (item is not null)
                yield return item;
        }

        if (ct.IsCancellationRequested)
            yield return new ErrorEvent(ErrorKind.Stopped, "Test stopped.");
        else if (terminal is ErrorEvent terminalError)
            yield return terminalError;
        else if (terminal is CompletedEvent && runner.LastExitCode is not null and not 0)
            yield return new ErrorEvent(ErrorKind.UnexpectedExit, runner.LastExitCode.Value.ToString());
        else if (terminal is not null)
            yield return terminal;
        else if (watchdog.IsCancellationRequested)
            yield return new ErrorEvent(ErrorKind.Timeout, "Keine Antwort vom Server.");
        else if (stderr.Count > 0)
            yield return ErrorEvent.FromText(string.Join(" ", stderr));
        else
            yield return new ErrorEvent(ErrorKind.UnexpectedExit, runner.LastExitCode?.ToString() ?? "?");
    }
}
