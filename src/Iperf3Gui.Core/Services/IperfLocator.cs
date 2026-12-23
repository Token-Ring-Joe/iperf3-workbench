using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Locate the installed iperf3 executable and check its version.</summary>
public interface IIperfLocator
{
    /// <summary>Search the saved path, PATH and known installation directories in order.</summary>
    Task<IperfStatus> CheckAsync(CancellationToken ct = default);

    /// <summary>Verify a user-selected executable before saving its path.</summary>
    Task<IperfStatus> AcceptPathAsync(string path, CancellationToken ct = default);
}

public sealed class IperfLocator(ISettingsService settings, IProcessStarter processes, IEnvironment environment) : IIperfLocator
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(5);

    private string ExecutableName => environment.Platform == Platform.Windows ? "iperf3.exe" : "iperf3";

    public async Task<IperfStatus> CheckAsync(CancellationToken ct = default)
    {
        var saved = settings.Settings.IperfPath;
        var savedInvalid = false;

        // 1) The saved path takes precedence.
        if (!string.IsNullOrWhiteSpace(saved))
        {
            var status = await CheckCandidateAsync(saved, ct);
            if (status is not null)
                return status;
            savedInvalid = true;
        }

        // 2) PATH, 3) known directories, with duplicate candidates removed.
        foreach (var candidate in Candidates().Distinct(PlatformComparison()))
        {
            var status = await CheckCandidateAsync(candidate, ct);
            if (status is not null)
                return status;
        }

        return new IperfStatus(savedInvalid ? IperfState.InvalidPath : IperfState.NotFound);
    }

    public async Task<IperfStatus> AcceptPathAsync(string path, CancellationToken ct = default)
    {
        var status = await CheckCandidateAsync(path, ct);
        if (status is null)
            return new IperfStatus(IperfState.InvalidPath, path);

        settings.Settings.IperfPath = path;
        settings.Save();
        return status;
    }

    /// <summary>Return the executable status if the candidate is usable, or <c>null</c>.</summary>
    private async Task<IperfStatus?> CheckCandidateAsync(string path, CancellationToken ct)
    {
        if (!environment.FileExists(path))
            return null;

        var output = await processes.RunAsync(path, "--version", TimeLimit, ct);
        var version = IperfVersion.Parse(output?.StdOut) ?? IperfVersion.Parse(output?.StdErr);
        if (version is null)
            return null;

        var state = version >= IperfVersion.Recommended ? IperfState.Ready : IperfState.Outdated;
        var help = await processes.RunAsync(path, "--help", TimeLimit, ct);
        return new IperfStatus(state, path, version)
        {
            Advanced = AdvancedCapabilities.FromHelp((help?.StdOut ?? "") + "\n" + (help?.StdErr ?? ""))
        };
    }

    /// <summary>Candidates from PATH and known operating system directories.</summary>
    private IEnumerable<string> Candidates()
    {
        var separator = environment.Platform == Platform.Windows ? ';' : ':';
        var pathDirectories = (environment.EnvironmentVariable("PATH") ?? "")
            .Split(separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.Trim('"'));

        return pathDirectories.Concat(KnownDirectories())
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Select(o => Combine(o, ExecutableName));
    }

    private IEnumerable<string> KnownDirectories() => environment.Platform switch
    {
        Platform.Windows =>
        [
            Under("ProgramFiles", "iperf3"),
            Under("ProgramFiles(x86)", "iperf3"),
            Under("USERPROFILE", @"scoop\shims"),
            Under("ProgramData", @"chocolatey\bin"),
            Under("LOCALAPPDATA", @"Microsoft\WinGet\Links"),
        ],
        Platform.MacOS => ["/opt/homebrew/bin", "/usr/local/bin", "/opt/local/bin"],
        _ => ["/usr/bin", "/usr/local/bin", "/snap/bin"],
    };

    /// <summary>Resolve a subdirectory of an environment variable, or an empty string if absent.</summary>
    private string Under(string environmentVariable, string subdirectory) =>
        environment.EnvironmentVariable(environmentVariable) is { Length: > 0 } root ? Combine(root, subdirectory) : "";

    /// <summary>Combine paths with the separator of the target platform, independent of the test host.</summary>
    private string Combine(string directory, string name)
    {
        var sep = environment.Platform == Platform.Windows ? '\\' : '/';
        return directory.TrimEnd('/', '\\') + sep + name;
    }

    private StringComparer PlatformComparison() =>
        environment.Platform == Platform.Windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
