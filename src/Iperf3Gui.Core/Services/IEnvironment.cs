namespace Iperf3Gui.Core.Services;

/// <summary>Operating system used to determine file and directory paths.</summary>
public enum Platform { Windows, MacOS, Linux }

/// <summary>Abstract file system and environment access so <see cref="IperfLocator"/> can be tested independently.</summary>
public interface IEnvironment
{
    Platform Platform { get; }
    bool FileExists(string path);
    string? EnvironmentVariable(string name);
}

/// <summary>Environment of the running process.</summary>
public sealed class SystemEnvironment : IEnvironment
{
    public Platform Platform { get; } =
        OperatingSystem.IsWindows() ? Platform.Windows :
        OperatingSystem.IsMacOS() ? Platform.MacOS : Platform.Linux;

    public bool FileExists(string path) => File.Exists(path);

    public string? EnvironmentVariable(string name) => Environment.GetEnvironmentVariable(name);
}
