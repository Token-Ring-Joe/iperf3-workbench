using System.Diagnostics;

namespace Iperf3Gui.Core.Services;

/// <summary>Output and exit code of a completed process.</summary>
public sealed record ProcessOutput(int ExitCode, string StdOut, string StdErr);

/// <summary>Run a short-lived process such as <c>iperf3 --version</c> and return its output.</summary>
public interface IProcessStarter
{
    /// <returns><c>null</c> when startup fails or the timeout expires.</returns>
    Task<ProcessOutput?> RunAsync(string filePath, string arguments, TimeSpan timeLimit, CancellationToken ct = default);
}

/// <summary>Process-backed implementation.</summary>
public sealed class ProcessStarter : IProcessStarter
{
    public async Task<ProcessOutput?> RunAsync(string filePath, string arguments, TimeSpan timeLimit, CancellationToken ct = default)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(filePath, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            },
        };

        try
        {
            if (!process.Start())
                return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // The file is not executable or permission is missing.
            return null;
        }

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeLimit);
        try
        {
            var stdout = process.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = process.StandardError.ReadToEndAsync(cts.Token);
            await process.WaitForExitAsync(cts.Token);
            return new ProcessOutput(process.ExitCode, await stdout, await stderr);
        }
        catch (OperationCanceledException)
        {
            // Terminate the process on timeout or cancellation.
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
