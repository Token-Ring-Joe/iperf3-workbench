using TestResult = Iperf3Gui.Core.Models.TestResult;
using Avalonia.VisualTree;
using System.Text.Json;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;
using Iperf3Gui.Services;
using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

/// <summary>History, Vergleich im Chart und Export (M6).</summary>
public sealed class HistoryTests : IDisposable
{
    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/local/bin/iperf3", new IperfVersion(3, 22, 1));
    private readonly string _ordner = Directory.CreateTempSubdirectory("iperf3gui-ui-").FullName;

    public void Dispose() => Directory.Delete(_ordner, recursive: true);

    private static async Task Wait(Func<bool> fertig)
    {
        for (var i = 0; i < 300 && !fertig(); i++)
        {
            await Task.Delay(10);
            TestHelper.Render(1);
        }
    }

    /// <summary>Führt nacheinander Tests mit den angegebenen Testdateien aus.</summary>
    private static async Task Runs(MainViewModel vm, params (string FilePath, Action<TestConfigViewModel> Options)[] runs)
    {
        foreach (var (_, options) in runs)
        {
            vm.Config.Host = "192.0.2.1";
            vm.Config.Duration = 3;
            options(vm.Config);
            var vorher = vm.History.Entries.Count;
            vm.Live.StartStopCommand.Execute(null);
            await Wait(() => !vm.Live.IsRunning && vm.History.Entries.Count > vorher);
        }
    }

    private static readonly (string, Action<TestConfigViewModel>)[] ThreeRuns =
    [
        ("3.22.1/tcp.jsonl", c => { }),
        ("3.22.1/tcp-reverse.jsonl", c => c.Reverse = true),
        ("3.22.1/tcp-bidir.jsonl", c => c.Bidirectional = true),
    ];

    private static FileRunner Runner() => new("3.22.1/tcp.jsonl", "3.22.1/tcp-reverse.jsonl", "3.22.1/tcp-bidir.jsonl", "3.22.1/tcp-parallel.jsonl");

    [AvaloniaFact]
    public async Task Fertiger_Lauf_landet_im_Verlauf_und_uebersteht_Neustart()
    {
        var filePath = Path.Combine(_ordner, "history.json");
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner(), history: new JsonHistoryStore(filePath));
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0]);
        f.Close();
        s.Dispose();

        // „Neustart“: neuer Container, gleiche FilePath
        var (f2, s2) = TestHelper.WindowWith(new FakeLocator(Ready), history: new JsonHistoryStore(filePath));
        using var _ = s2;
        var eintrag = Assert.Single(((MainViewModel)f2.DataContext!).History.Entries);
        Assert.StartsWith("TCP · ↑ ", eintrag.Info);
        Assert.Contains("192.0.2.1", eintrag.Title);
    }

    [AvaloniaFact]
    public async Task Auswahl_zeigt_alten_Lauf()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner());
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0], ThreeRuns[1]);

        // Ältester Lauf (TCP, nur Send) unten in der Liste
        vm.History.Selected = vm.History.Entries[^1];
        TestHelper.Render();

        Assert.True(vm.Live.ShowSend);
        Assert.False(vm.Live.ShowReceive);
        Assert.Equal(3, vm.Live.SendPoints.Count);
        Assert.StartsWith("Lauf vom ", vm.Live.StatusText);
        Assert.Same(vm.History.Entries[^1].Result, vm.Live.CurrentResult);
    }

    [AvaloniaFact]
    public async Task Drei_Laeufe_ueberlagern_vierter_gesperrt()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner());
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        // Fünf Läufe: [0] wird angezeigt, [1]–[3] verglichen, [4] ist der vierte Vergleich
        await Runs(vm, [.. ThreeRuns, ("3.22.1/tcp-parallel.jsonl", c => c.Streams = 4), ("3.22.1/tcp-parallel.jsonl", c => c.Streams = 4)]);
        var e = vm.History.Entries;
        Assert.Equal(5, e.Count);

        foreach (var v in e.Skip(1).Take(3))
            v.IsCompared = true;
        TestHelper.Render();

        // 2 eigene Series + TCP-Parallel (1) + Bidir (2) + TCP-Reverse (1)
        Assert.Equal(2 + 4, vm.Live.Series.Count);
        Assert.False(e[4].CanCompare);
        Assert.All(e.Skip(1).Take(3), v => Assert.NotNull(v.Marker));

        // Einen abwählen: vierter wieder wählbar, angezeigter bleibt gesperrt
        e[1].IsCompared = false;
        Assert.True(e[4].CanCompare);
        Assert.False(e[0].CanCompare);
    }

    [AvaloniaFact]
    public async Task Angezeigter_Lauf_ist_nicht_vergleichbar()
    {
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner());
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0], ThreeRuns[1]);
        var e = vm.History.Entries;

        // Neuester Lauf wird angezeigt: Häkchen gesperrt
        Assert.False(e[0].CanCompare);
        e[1].IsCompared = true;
        Assert.Equal(3, vm.Live.Series.Count);

        // Verglichenen Lauf display: fällt aus dem Vergleich, keine doppelte CreateLine
        vm.History.Selected = e[1];
        TestHelper.Render();
        Assert.False(e[1].IsCompared);
        Assert.False(e[1].CanCompare);
        Assert.True(e[1].IsDisplayed);
        Assert.False(e[0].IsDisplayed);
        Assert.True(e[0].CanCompare);
        Assert.Equal(2, vm.Live.Series.Count);
    }

    [AvaloniaFact]
    public async Task Loeschen_entfernt_Eintrag_und_Vergleich()
    {
        var store = new FakeVerlauf();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner(), history: store);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0], ThreeRuns[1]);
        vm.History.Entries[1].IsCompared = true;

        vm.History.DeleteCommand.Execute(vm.History.Entries[1]);

        Assert.Single(vm.History.Entries);
        Assert.Single(store.Runs);
        Assert.Equal(2, vm.Live.Series.Count);
    }

    [AvaloniaFact]
    public async Task Alle_loeschen_leert_Verlauf()
    {
        var store = new FakeVerlauf();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner(), history: store);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0], ThreeRuns[1]);
        vm.History.Entries[1].IsCompared = true;
        Assert.True(f.AlleLoeschenKnopf.IsVisible);

        // Rückfrage öffnen und für die Sichtprüfung festhalten
        f.AlleLoeschenKnopf.Flyout!.ShowAt(f.AlleLoeschenKnopf);
        TestHelper.Render();
        using (var bild = f.CaptureRenderedFrame()!)
            Screenshot.Save(bild, "history-alle-delete.png");
        f.AlleLoeschenKnopf.Flyout.Hide();

        vm.History.DeleteAllCommand.Execute(null);
        TestHelper.Render();

        Assert.Empty(vm.History.Entries);
        Assert.Empty(store.Runs);
        Assert.True(vm.History.IsEmpty);
        Assert.Equal(2, vm.Live.Series.Count);
        Assert.False(f.AlleLoeschenKnopf.IsVisible);
    }

    [AvaloniaFact]
    public async Task Alle_loeschen_per_Mausklick()
    {
        var store = new FakeVerlauf();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: Runner(), history: store);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0]);

        // Wie ein Nutzer: „Alle löschen“ anklicken, dann „Löschen“ in der Rückfrage
        Click(f, f.AlleLoeschenKnopf);
        var inhalt = (Avalonia.Controls.Control)((Avalonia.Controls.Flyout)f.AlleLoeschenKnopf.Flyout!).Content!;
        var bestaetigen = inhalt.GetVisualDescendants().OfType<Avalonia.Controls.Button>()
            .First(b => b.Name == "AlleLoeschenBestaetigen");
        Click(f, bestaetigen);

        Assert.Empty(vm.History.Entries);
        Assert.Empty(store.Runs);
        Assert.False(f.AlleLoeschenKnopf.Flyout!.IsOpen);
    }

    [AvaloniaFact]
    public async Task Export_und_Theme_per_Mausklick_im_Menue()
    {
        var auswahl = new FakeFilePicker(null) { ExportOrdner = _ordner };
        var settings = new FakeSettings();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings, runner: new FileRunner("3.22.1/tcp.jsonl"), filePicker: auswahl);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        await Runs(vm, ThreeRuns[0]);
        try
        {
            // Export ▾ → CSV
            Click(f, f.ExportKnopf);
            var csv = ((Avalonia.Controls.MenuFlyout)f.ExportKnopf.Flyout!).Items.OfType<Avalonia.Controls.MenuItem>().First();
            Click(f, csv);
            await Wait(() => Directory.GetFiles(_ordner, "*.csv").Length > 0);
            Assert.Single(Directory.GetFiles(_ordner, "*.csv"));

            // ◐ → Dark
            Click(f, f.ThemeKnopf);
            var dark = ((Avalonia.Controls.MenuFlyout)f.ThemeKnopf.Flyout!).Items.OfType<Avalonia.Controls.MenuItem>().Last();
            Click(f, dark);
            Assert.Equal(ThemeChoice.Dark, settings.Settings.Theme);
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    /// <summary>Echter Mausklick (Drücken und Loslassen) auf die Mitte eines Steuerelements.</summary>
    private static void Click(Avalonia.Controls.Window f, Avalonia.Controls.Control c)
    {
        var mitte = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), f)!.Value;
        f.MouseMove(mitte);
        f.MouseDown(mitte, Avalonia.Input.MouseButton.Left);
        f.MouseUp(mitte, Avalonia.Input.MouseButton.Left);
        TestHelper.Render();
    }

    [AvaloniaFact]
    public async Task Export_als_csv_json_und_png()
    {
        var auswahl = new FakeFilePicker(null) { ExportOrdner = _ordner };
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), runner: new FileRunner("3.22.1/tcp-bidir.jsonl"), filePicker: auswahl);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        Assert.False(vm.ExportAvailable);
        await Runs(vm, ThreeRuns[2]);
        Assert.True(vm.ExportAvailable);

        foreach (var format in new[] { "csv", "json", "png" })
        {
            await vm.ExportCommand.ExecuteAsync(format);
            TestHelper.Render();
        }

        var dateien = Directory.GetFiles(_ordner).ToDictionary(d => Path.GetExtension(d));
        var csv = await File.ReadAllLinesAsync(dateien[".csv"]);
        Assert.Equal(1 + 6, csv.Length); // Kopf + 3 s × 2 Richtungen
        var json = JsonSerializer.Deserialize<TestResult>(await File.ReadAllTextAsync(dateien[".json"]), JsonHistoryStore.JsonOptions)!;
        Assert.True(json.Configuration.Bidirectional);
        var png = await File.ReadAllBytesAsync(dateien[".png"]);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
        Assert.StartsWith("Exportiert: ", vm.Live.StatusText);

        // PNG für die Sichtprüfung neben die Testbinärdateien legen
        File.Copy(dateien[".png"], Path.Combine(AppContext.BaseDirectory, "export-chart.png"), overwrite: true);
    }

    [AvaloniaTheory]
    [InlineData("light", "de")]
    [InlineData("dark", "de")]
    [InlineData("light", "en")]
    [InlineData("dark", "en")]
    public async Task Screenshot_mit_Vergleich(string theme, string language)
    {
        var settings = new FakeSettings();
        settings.Settings.Language = language;
        Application.Current!.RequestedThemeVariant = theme == "dark" ? ThemeVariant.Dark : ThemeVariant.Light;
        try
        {
            var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings, runner: Runner());
            using var _ = s;
            var vm = (MainViewModel)f.DataContext!;
            await Runs(vm, ThreeRuns);
            vm.History.Entries[1].IsCompared = true;
            vm.History.Entries[2].IsCompared = true;
            vm.History.Selected = vm.History.Entries[0];

            // Chart-Animationen auslaufen lassen
            for (var i = 0; i < 60; i++)
            {
                await Task.Delay(20);
                TestHelper.Render(1);
            }
            using var bild = f.CaptureRenderedFrame()!;
            // Deutsch für die Sichtprüfung, Englisch für die README
            Screenshot.Save(bild, language == "de" ? $"history-{theme}.png" : $"readme-{(theme == "light" ? "light" : "dark")}.png");
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            Localization.Instance.Set("de");
        }
    }
}
