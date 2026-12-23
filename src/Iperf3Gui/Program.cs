using Avalonia;

namespace Iperf3Gui;

internal static class Program
{
    /// <summary>Einstiegspunkt der Desktop-Anwendung.</summary>
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>Avalonia-Configuration; wird auch vom Designer genutzt.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
