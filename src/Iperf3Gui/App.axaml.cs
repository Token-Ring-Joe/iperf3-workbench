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
    /// <summary>Application dependency injection container, available after initialization.</summary>
    public IServiceProvider Services { get; private set; } = null!;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        Services = ConfigureServices();

        // Apply the saved language and theme before opening the first window.
        var settings = Services.GetRequiredService<ISettingsService>().Settings;
        Localization.Instance.Set(settings.Language);
        MainViewModel.ApplyTheme(settings.Theme);

        // Resolve the main window and inject its view model.
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = Services.GetRequiredService<MainWindow>();
            // Stop child processes on application exit, including external termination.
            desktop.Exit += (_, _) => IperfRunner.StopAll();
        }
        AppDomain.CurrentDomain.ProcessExit += (_, _) => IperfRunner.StopAll();
        AppDomain.CurrentDomain.UnhandledException += (_, _) => IperfRunner.StopAll();

        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Register services, view models and views.</summary>
    /// <param name="configure">Optional registration overrides, for example test doubles.</param>
    internal static ServiceProvider ConfigureServices(Action<IServiceCollection>? configure = null)
    {
        var services = new ServiceCollection();

        // Core services.
        services.AddSingleton<ISettingsService>(_ => new JsonSettingsService());
        services.AddSingleton<IEnvironment, SystemEnvironment>();
        services.AddSingleton<IProcessStarter, ProcessStarter>();
        services.AddSingleton<IIperfLocator, IperfLocator>();
        services.AddSingleton<IHistoryStore>(_ => new JsonHistoryStore());
        services.AddTransient<IIperfRunner, IperfRunner>();
        services.AddTransient<IIperfTestService, IperfTestService>(); // eigener Runner je Test

        // UI services use the current main window for file selection.
        services.AddSingleton<IFilePicker>(_ => new FilePicker(() =>
            (Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow));

        // View models and views.
        services.AddSingleton<Func<IIperfTestService>>(sp => () => sp.GetRequiredService<IIperfTestService>());
        services.AddSingleton<StartViewModel>();
        services.AddSingleton<TestConfigViewModel>();
        services.AddSingleton<LiveViewModel>();
        services.AddSingleton<HistoryViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<MainWindow>();

        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }
}
