using System.Diagnostics;

namespace Iperf3Gui.Core.Services;

/// <summary>Ausgabe eines beendeten Prozesses.</summary>
public sealed record ProcessOutput(int ExitCode, string StdOut, string StdErr);

/// <summary>Startet kurze Prozesse und liefert deren Ausgabe (z. B. <c>iperf3 --version</c>).</summary>
public interface IProcessStarter
{
    /// <returns><c>null</c>, wenn der Prozess nicht startet oder das TimeLimit überschreitet.</returns>
    Task<ProcessOutput?> RunAsync(string filePath, string argumente, TimeSpan timeLimit, CancellationToken ct = default);
}

/// <summary>Echte Umsetzung über <see cref="Process"/>.</summary>
public sealed class ProcessStarter : IProcessStarter
{
    public async Task<ProcessOutput?> RunAsync(string filePath, string argumente, TimeSpan timeLimit, CancellationToken ct = default)
    {
        using var prozess = new Process
        {
            StartInfo = new ProcessStartInfo(filePath, argumente)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };

        try
        {
            if (!prozess.Start())
                return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // FilePath ist kein ausführbares Executable oder fehlt die Berechtigung
            return null;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeLimit);
        try
        {
            var stdout = prozess.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = prozess.StandardError.ReadToEndAsync(cts.Token);
            await prozess.WaitForExitAsync(cts.Token);
            return new ProcessOutput(prozess.ExitCode, await stdout, await stderr);
        }
        catch (OperationCanceledException)
        {
            // TimeLimit oder Disconnected: Prozess nicht weiterlaufen lassen
            try { prozess.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
