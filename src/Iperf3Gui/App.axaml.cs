using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;
using Iperf3Gui.ViewModels;
using Iperf3Gui.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Iperf3Gui;

public partial class App : Application
{
    /// <summary>DI-Container der Anwendung; steht nach dem Start zur Verfügung.</summary>
    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Services = ConfigureServices();

        // Gespeicherte Language und Darstellung vor dem ersten Window set
        var settings = Services.GetRequiredService<ISettingsService>().Settings;
        Localization.Instance.Set(settings.Language);
        MainViewModel.ApplyTheme(settings.Theme);

        // Hauptfenster aus dem Container holen, ViewModel wird injiziert
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = Services.GetRequiredService<MainWindow>();
            // Beim Terminate kein iperf3 zurücklassen, auch bei Disconnected über das System
            desktop.Exit += (_, _) => IperfRunner.StopAll();
        }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => IperfRunner.StopAll();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => IperfRunner.StopAll();

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Registriert Services, ViewModels und Views.</summary>
    /// <param name="anpassen">Optional: Registrierungen ersetzen (z. B. Fakes in Tests).</param>
    internal static ServiceProvider ConfigureServices(Action<IServiceCollection>? anpassen = null)
    {
        var services = new ServiceCollection();

        // Core-Services
        services.AddSingleton<ISettingsService>(_ => new JsonSettingsService());
        services.AddSingleton<IEnvironment, SystemEnvironment>();
        services.AddSingleton<IProcessStarter, ProcessStarter>();
        services.AddSingleton<IIperfLocator, IperfLocator>();
        services.AddSingleton<IHistoryStore>(_ => new JsonHistoryStore());
        services.AddTransient<IIperfRunner, IperfRunner>();
        services.AddTransient<IIperfTestService, IperfTestService>(); // eigener Runner je Test

        // UI-Services: Dateiauswahl braucht das aktuelle Hauptfenster
        services.AddSingleton<IFilePicker>(_ => new FilePicker(() =>
            (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow));

        // ViewModels und Views
        services.AddSingleton<Func<IIperfTestService>>(sp => () => sp.GetRequiredService<IIperfTestService>());
        services.AddSingleton<StartViewModel>();
        services.AddSingleton<TestConfigViewModel>();
        services.AddSingleton<LiveViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<MainWindow>();

        anpassen?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
