namespace Iperf3Gui.Core.Services;

/// <summary>Betriebssystem, für das Pfade und Dateinamen gebildet werden.</summary>
public enum Platform { Windows, MacOS, Linux }

/// <summary>
/// Zugriff auf Dateisystem und Umgebungsvariablen; als Schnittstelle, damit der
/// <see cref="IperfLocator"/> ohne echtes System testbar ist.
/// </summary>
public interface IEnvironment
{
    Platform Platform { get; }
    bool FileExists(string path);
    string? EnvironmentVariable(string name);
}

/// <summary>Echte Umgebung des laufenden Prozesses.</summary>
public sealed class SystemEnvironment : IEnvironment
{
    public Platform Platform { get; } =
        OperatingSystem.IsWindows() ? Platform.Windows :
        OperatingSystem.IsMacOS() ? Platform.MacOS : Platform.Linux;

    public bool FileExists(string path) => File.Exists(path);

    public string? EnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);
}
