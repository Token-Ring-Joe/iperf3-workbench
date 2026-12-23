using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Services;
using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

/// <summary>Language und Darstellung zur Laufzeit wechseln (M7).</summary>
public partial class LanguageThemeTests
{
    private static readonly IperfStatus Ready = new(IperfState.Ready, "/usr/local/bin/iperf3", new IperfVersion(3, 22, 1));

    /// <summary>Quellordner der App, ermittelt über den Path dieser FilePath.</summary>
    private static string AppOrdner([CallerFilePath] string filePath = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(filePath)!, "..", "..", "src", "Iperf3Gui"));

    [GeneratedRegex(@"\{l:T (\w+)\}")]
    private static partial Regex XamlSchluessel();

    [GeneratedRegex(@"L\[""(\w+)""\]|\.T\(""(\w+)""|Instance\[""(\w+)""\]|new\(""(Validate\w+)""")]
    private static partial Regex CodeSchluessel();

    [Theory]
    [InlineData("de-DE", "de")]
    [InlineData("de-AT", "de")]
    [InlineData("de-CH", "de")]
    [InlineData("en-US", "en")]
    [InlineData("fr-FR", "en")]
    [InlineData("", "en")]
    public void Erster_Start_waehlt_Sprache_nach_System(string kultur, string erwartet) =>
        Assert.Equal(erwartet, Localization.LanguageFor(System.Globalization.CultureInfo.GetCultureInfo(kultur)));

    [Fact]
    public void Beide_Sprachen_haben_dieselben_Schluessel() =>
        Assert.Equal(Localization.Instance.Key("de").Order(), Localization.Instance.Key("en").Order());

    [Fact]
    public void Alle_verwendeten_Schluessel_existieren()
    {
        var ordner = AppOrdner();
        var kern = Path.GetFullPath(Path.Combine(ordner, "..", "Iperf3Gui.Core"));
        var benutzt = new HashSet<string>();
        foreach (var f in Directory.EnumerateFiles(ordner, "*.axaml", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")))
            foreach (Match m in XamlSchluessel().Matches(File.ReadAllText(f)))
                benutzt.Add(m.Groups[1].Value);
        foreach (var f in Directory.EnumerateFiles(ordner, "*.cs", SearchOption.AllDirectories)
                     .Concat(Directory.EnumerateFiles(kern, "*.cs", SearchOption.AllDirectories))
                     .Where(f => !f.Contains("/obj/") && !f.Contains("/bin/")))
            foreach (Match m in CodeSchluessel().Matches(File.ReadAllText(f)))
                benutzt.Add(m.Groups.Values.Skip(1).First(g => g.Success).Value);

        Assert.True(benutzt.Count > 50, $"nur {benutzt.Count} Schlüssel gefunden");
        Assert.Empty(benutzt.Except(Localization.Instance.Key("de")));
    }

    [Fact]
    public void Keine_festen_Texte_in_XAML()
    {
        // Erlaubt: Produktname, Protokolle, Sprachkürzel, Exportformate und Symbole
        string[] erlaubt = ["iperf3", "iperf3 Workbench", "TCP", "UDP", "DE", "EN", "CSV", "JSON", "PNG", "✕", "◐"];
        var attribut = new Regex(@"\b(Text|Content|Header|ToolTip\.Tip|PlaceholderText|Title)=""([^""{]+)""");
        var funde = Directory.EnumerateFiles(AppOrdner(), "*.axaml", SearchOption.AllDirectories)
            .Where(f => !f.Contains("/obj/") && !f.Contains("/bin/"))
            .SelectMany(f => attribut.Matches(File.ReadAllText(f)).Select(m => m.Groups[2].Value))
            .Where(t => !erlaubt.Contains(t))
            .ToList();
        Assert.Empty(funde);
    }

    [AvaloniaFact]
    public async Task Sprachwechsel_ohne_Neustart()
    {
        var settings = new FakeSettings();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings, runner: new FileRunner("3.22.1/tcp.jsonl"));
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        Assert.Equal("Bereit", vm.Live.StatusText);

        vm.IsEnglish = true;
        TestHelper.Render();
        Assert.Equal("Server (host or IP)", f.HostEingabe.PlaceholderText);
        Assert.Equal("Ready", vm.Live.StatusText);
        Assert.Equal("Time (s)", vm.Live.XAxes[0].Name);
        Assert.Equal("en", settings.Settings.Language);
        Assert.True(f.SpracheEn.IsChecked);

        // Lauf auf Englisch, danach zurück auf Deutsch: Statusmeldung wechselt mit
        vm.Config.Host = "192.0.2.1";
        vm.Config.Duration = 3;
        vm.Live.StartStopCommand.Execute(null);
        for (var i = 0; i < 200 && (vm.Live.IsRunning || vm.Live.StatusText == "Ready"); i++)
        {
            await Task.Delay(10);
            TestHelper.Render(1);
        }
        Assert.StartsWith("Done · ", vm.Live.StatusText);
        Assert.Matches(@"^\d\d/\d\d ", vm.History.Entries[0].Title);

        vm.IsGerman = true;
        TestHelper.Render();
        Assert.StartsWith("Fertig · ", vm.Live.StatusText);
        Assert.Equal("Server (Host oder IP)", f.HostEingabe.PlaceholderText);
        Assert.Matches(@"^\d\d\.\d\d\. ", vm.History.Entries[0].Title);
    }

    [AvaloniaFact]
    public void Theme_wechselt_und_wird_gespeichert()
    {
        var settings = new FakeSettings();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings);
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        try
        {
            vm.ThemeDark = true;
            TestHelper.Render();
            Assert.Equal(ThemeVariant.Dark, f.ActualThemeVariant);
            Assert.Equal(ThemeChoice.Dark, settings.Settings.Theme);
            Assert.False(vm.ThemeSystem);

            vm.ThemeLight = true;
            TestHelper.Render();
            Assert.Equal(ThemeVariant.Light, f.ActualThemeVariant);
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [AvaloniaFact]
    public void Theme_wechselt_per_Klick_im_Menue()
    {
        var settings = new FakeSettings();
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings);
        using var _ = s;
        try
        {
            // Menü öffnen und auf „Dark“ click wie ein Nutzer
            var menue = (Avalonia.Controls.MenuFlyout)f.ThemeKnopf.Flyout!;
            menue.ShowAt(f.ThemeKnopf);
            TestHelper.Render();
            var dark = menue.Items.OfType<Avalonia.Controls.MenuItem>().Last();
            dark.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Avalonia.Controls.MenuItem.ClickEvent));
            TestHelper.Render();

            Assert.Equal(ThemeVariant.Dark, f.ActualThemeVariant);
            Assert.Equal(ThemeChoice.Dark, settings.Settings.Theme);
            Assert.True(dark.IsChecked);
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
        }
    }

    [AvaloniaFact]
    public async Task Screenshot_englisch_dunkel_mit_Menue()
    {
        var settings = new FakeSettings();
        settings.Settings.Language = "en";
        var (f, s) = TestHelper.WindowWith(new FakeLocator(Ready), settings: settings, runner: new FileRunner("3.22.1/udp.jsonl"));
        using var _ = s;
        var vm = (MainViewModel)f.DataContext!;
        try
        {
            vm.ThemeDark = true;
            vm.Config.Host = "192.0.2.1";
            vm.Config.Duration = 3;
            vm.Config.IsUdp = true;
            vm.Live.StartStopCommand.Execute(null);
            for (var i = 0; i < 200 && (vm.Live.IsRunning || vm.Live.StatusText == "Ready"); i++)
            {
                await Task.Delay(10);
                TestHelper.Render(1);
            }
            for (var i = 0; i < 60; i++)
            {
                await Task.Delay(20);
                TestHelper.Render(1);
            }
            f.ThemeKnopf.Flyout!.ShowAt(f.ThemeKnopf);
            TestHelper.Render();
            using var bild = f.CaptureRenderedFrame()!;
            Screenshot.Save(bild, "language-englisch-dark.png");
            f.ThemeKnopf.Flyout.Hide();
        }
        finally
        {
            Application.Current!.RequestedThemeVariant = ThemeVariant.Default;
            Localization.Instance.Set("de");
        }
    }
}
