using TestResult = Iperf3Gui.Core.Models.TestResult;
using System.Runtime.CompilerServices;
using Avalonia.Headless;
using Avalonia.Threading;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;
using Iperf3Gui.Views;
using Microsoft.Extensions.DependencyInjection;

namespace Iperf3Gui.Tests;

/// <summary>Locator mit festem Result, damit UI-Tests nicht vom installierten iperf3 abhängen.</summary>
internal sealed class FakeLocator(IperfStatus status) : IIperfLocator
{
    public IperfStatus Status { get; set; } = status;
    public IperfStatus? NachAuswahl { get; set; }

    public Task<IperfStatus> CheckAsync(CancellationToken ct = default) => Task.FromResult(Status);

    public Task<IperfStatus> AcceptPathAsync(string path, CancellationToken ct = default) =>
        Task.FromResult(NachAuswahl ?? new IperfStatus(IperfState.InvalidPath, path));
}

/// <summary>Dateiauswahl, die sofort einen festen Path liefert.</summary>
internal sealed class FakeFilePicker(string? path) : IFilePicker
{
    /// <summary>Ordner, in den „Save under“ schreibt; <c>null</c> = Disconnected.</summary>
    public string? ExportOrdner { get; set; }

    public Task<string?> ChooseIperfAsync() => Task.FromResult(path);

    public Task<string?> SaveAsAsync(string vorschlag, string endung) =>
        Task.FromResult(ExportOrdner is null ? null : Path.Combine(ExportOrdner, vorschlag + "." + endung));
}

/// <summary>History nur im Store, damit Tests nicht ins Benutzerprofil schreiben.</summary>
internal sealed class FakeVerlauf : IHistoryStore
{
    private readonly List<TestResult> _runs = [];
    public IReadOnlyList<TestResult> Runs => _runs;
    public void Add(TestResult result) => _runs.Insert(0, result);
    public void Remove(Guid id) => _runs.RemoveAll(l => l.Id == id);
    public void Clear() => _runs.Clear();
}

internal sealed class FakeLinuxUmgebung : IEnvironment
{
    public Platform Platform => Platform.Linux;
    public bool FileExists(string path) => false;
    public string? EnvironmentVariable(string name) => null;
}

/// <summary>
/// Spielt echte iperf3-Ausgaben ab: beim n-ten Start die n-te FilePath (die letzte wiederholt sich).
/// Mit <see cref="Wait"/> hält der „Prozess“ nach der ersten ParseLine an, bis der Test stopped wird.
/// </summary>
internal sealed class FileRunner(params string[] dateien) : IIperfRunner
{
    public bool Wait { get; init; }
    public IReadOnlyList<string>? Argumente { get; private set; }
    public int Aufrufe { get; private set; }
    public int? LastExitCode => 0;

    public async IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> argumente, [EnumeratorCancellation] CancellationToken ct = default)
    {
        Argumente = argumente;
        var filePath = dateien[Math.Min(Aufrufe++, dateien.Length - 1)];
        await Task.Yield();
        foreach (var z in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Testdaten", filePath)))
        {
            yield return new OutputLine(z, false);
            if (Wait)
                await Task.Delay(Timeout.Infinite, ct);
        }
    }
}

/// <summary>Settings nur im Store; zählt Speichervorgänge.</summary>
internal sealed class FakeSettings : ISettingsService
{
    public AppSettings Settings { get; } = new();
    public int Saved { get; private set; }
    public void Save() => Saved++;
}

internal static class TestHelper
{
    /// <summary>Erzeugt das Hauptfenster mit Fakes, zeigt es und lässt den Start-Check laufen.</summary>
    public static (MainWindow Window, ServiceProvider Services) WindowWith(
        FakeLocator locator, string? auswahl = null, FakeSettings? settings = null, IIperfRunner? runner = null,
        IHistoryStore? history = null, FakeFilePicker? filePicker = null)
    {
        var services = App.ConfigureServices(s =>
        {
            s.AddSingleton<IIperfLocator>(locator);
            s.AddSingleton<IFilePicker>(filePicker ?? new FakeFilePicker(auswahl));
            s.AddSingleton(history ?? new FakeVerlauf());
            s.AddSingleton<IEnvironment>(new FakeLinuxUmgebung());
            s.AddSingleton<ISettingsService>(settings ?? new FakeSettings());
            if (runner is not null)
                s.AddSingleton(runner);
        });
        // Tests prüfen deutsche Texte, sofern nicht anders eingestellt
        Localization.Instance.Set((settings?.Settings.Language) ?? "de");
        var window = services.GetRequiredService<MainWindow>();
        window.Show();
        Render();
        return (window, services);
    }

    /// <summary>Dispatcher und Render-Timer einige Runden laufen lassen.</summary>
    public static void Render(int runden = 10)
    {
        for (var i = 0; i < runden; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }
    }
}
