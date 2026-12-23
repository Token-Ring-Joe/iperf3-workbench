using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Sucht ein installiertes iperf3 und prüft dessen Version.</summary>
public interface IIperfLocator
{
    /// <summary>Sucht in der Reihenfolge: gespeicherter Path, PATH, bekannte Ordner.</summary>
    Task<IperfStatus> CheckAsync(CancellationToken ct = default);

    /// <summary>Prüft einen vom Nutzer gewählten Path und speichert ihn, wenn er gültig ist.</summary>
    Task<IperfStatus> AcceptPathAsync(string path, CancellationToken ct = default);
}

public sealed class IperfLocator(ISettingsService settings, IProcessStarter prozesse, IEnvironment umgebung) : IIperfLocator
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(5);

    private string ExecutableName => umgebung.Platform == Platform.Windows ? "iperf3.exe" : "iperf3";

    public async Task<IperfStatus> CheckAsync(CancellationToken ct = default)
    {
        var saved = settings.Settings.IperfPath;
        var gespeichertUngueltig = false;

        // 1) Gespeicherter Path hat Vorrang
        if (!string.IsNullOrWhiteSpace(saved))
        {
            var status = await CheckCandidateAsync(saved, ct);
            if (status is not null)
                return status;
            gespeichertUngueltig = true;
        }

        // 2) PATH, 3) bekannte Ordner; doppelte Einträge nur einmal prüfen
        foreach (var kandidat in Candidates().Distinct(PlatformComparison()))
        {
            var status = await CheckCandidateAsync(kandidat, ct);
            if (status is not null)
                return status;
        }

        return new IperfStatus(gespeichertUngueltig ? IperfState.InvalidPath : IperfState.NotFound);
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

    /// <summary>Liefert den Status, wenn under dem Path ein lauffähiges iperf3 liegt, sonst <c>null</c>.</summary>
    private async Task<IperfStatus?> CheckCandidateAsync(string path, CancellationToken ct)
    {
        if (!umgebung.FileExists(path))
            return null;

        var ausgabe = await prozesse.RunAsync(path, "--version", TimeLimit, ct);
        var version = IperfVersion.Parse(ausgabe?.StdOut) ?? IperfVersion.Parse(ausgabe?.StdErr);
        if (version is null)
            return null;

        var state = version >= IperfVersion.Recommended ? IperfState.Ready : IperfState.Outdated;
        var help = await prozesse.RunAsync(path, "--help", TimeLimit, ct);
        return new IperfStatus(state, path, version)
        {
            Advanced = AdvancedCapabilities.FromHelp((help?.StdOut ?? "") + "\n" + (help?.StdErr ?? ""))
        };
    }

    /// <summary>Alle Candidates aus PATH und den bekannten Ordnern des Betriebssystems.</summary>
    private IEnumerable<string> Candidates()
    {
        var trenner = umgebung.Platform == Platform.Windows ? ';' : ':';
        var pathOrdner = (umgebung.EnvironmentVariable("PATH") ?? "")
            .Split(trenner, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(o => o.Trim('"'));

        return pathOrdner.Concat(KnownDirectories())
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Select(o => Combine(o, ExecutableName));
    }

    private IEnumerable<string> KnownDirectories() => umgebung.Platform switch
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

    /// <summary>Ordner unterhalb einer Umgebungsvariable; leer, wenn die EnvironmentVariable fehlt.</summary>
    private string Under(string environmentVariable, string unterordner) =>
        umgebung.EnvironmentVariable(environmentVariable) is { Length: > 0 } basis ? Combine(basis, unterordner) : "";

    /// <summary>Verbindet Pfade mit dem Trenner der Zielplattform (unabhängig vom Testsystem).</summary>
    private string Combine(string ordner, string name)
    {
        var sep = umgebung.Platform == Platform.Windows ? '\\' : '/';
        return ordner.TrimEnd('/', '\\') + sep + name;
    }

    private StringComparer PlatformComparison() =>
        umgebung.Platform == Platform.Windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
