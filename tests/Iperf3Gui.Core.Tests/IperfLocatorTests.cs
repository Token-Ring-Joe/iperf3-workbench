using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public class IperfLocatorTests
{
    /// <summary>Gefälschte Umgebung: Dateien, Variables und die jeweilige --version-Ausgabe.</summary>
    private sealed class FakeEnvironment(Platform platform) : IEnvironment, IProcessStarter
    {
        public Dictionary<string, string> Programs { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> Variables { get; } = [];
        public List<string> Aufrufe { get; } = [];

        public Platform Platform => platform;
        public bool FileExists(string path) => Programs.ContainsKey(path);
        public string? EnvironmentVariable(string name) => Variables.GetValueOrDefault(name);

        public Task<ProcessOutput?> RunAsync(string filePath, string argumente, TimeSpan timeLimit, CancellationToken ct = default)
        {
            Aufrufe.Add(filePath);
            return Task.FromResult<ProcessOutput?>(new ProcessOutput(0, Programs[filePath], ""));
        }
    }

    private sealed class FakeSettings : ISettingsService
    {
        public AppSettings Settings { get; } = new();
        public int Saved { get; private set; }
        public void Save() => Saved++;
    }

    private const string V322 = "iperf 3.22.1 (cJSON 1.7.15)";
    private const string V316 = "iperf 3.16 (cJSON 1.7.15)";

    private static (IperfLocator, FakeEnvironment, FakeSettings) Create(Platform p = Platform.Linux)
    {
        var u = new FakeEnvironment(p);
        var s = new FakeSettings();
        return (new IperfLocator(s, u, u), u, s);
    }

    [Fact]
    public async Task Gefunden_im_PATH_aktuelle_Version_ist_Bereit()
    {
        var (locator, u, _) = Create();
        u.Variables["PATH"] = "/home/x/bin:/usr/local/bin";
        u.Programs["/usr/local/bin/iperf3"] = V322;

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(IperfState.Ready, status.State);
        Assert.Equal("/usr/local/bin/iperf3", status.Path);
        Assert.Equal(new IperfVersion(3, 22, 1), status.Version);
    }

    [Fact]
    public async Task Alte_Version_ist_Veraltet_aber_nutzbar()
    {
        var (locator, u, _) = Create();
        u.Programs["/usr/bin/iperf3"] = V316; // nur bekannter Ordner, PATH leer

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(IperfState.Outdated, status.State);
        Assert.True(status.Usable);
    }

    [Fact]
    public async Task Nichts_vorhanden_ist_NichtGefunden()
    {
        var (locator, _, _) = Create();
        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);
        Assert.Equal(IperfState.NotFound, status.State);
        Assert.False(status.Usable);
    }

    [Fact]
    public async Task Gespeicherter_Pfad_fehlt_und_sonst_nichts_ist_PfadUngueltig()
    {
        var (locator, _, s) = Create();
        s.Settings.IperfPath = "/opt/weg/iperf3";

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(IperfState.InvalidPath, status.State);
    }

    [Fact]
    public async Task Gespeicherter_Pfad_fehlt_aber_PATH_hat_iperf3()
    {
        var (locator, u, s) = Create();
        s.Settings.IperfPath = "/opt/weg/iperf3";
        u.Variables["PATH"] = "/usr/bin";
        u.Programs["/usr/bin/iperf3"] = V322;

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(IperfState.Ready, status.State);
        Assert.Equal("/usr/bin/iperf3", status.Path);
    }

    [Fact]
    public async Task Gespeicherter_Pfad_hat_Vorrang_vor_PATH()
    {
        var (locator, u, s) = Create();
        s.Settings.IperfPath = "/opt/iperf/iperf3";
        u.Programs["/opt/iperf/iperf3"] = V316;
        u.Variables["PATH"] = "/usr/bin";
        u.Programs["/usr/bin/iperf3"] = V322;

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal("/opt/iperf/iperf3", status.Path);
        Assert.Equal(["/opt/iperf/iperf3", "/opt/iperf/iperf3"], u.Aufrufe);
    }

    [Fact]
    public async Task Fremdes_Programm_gleichen_Namens_wird_uebersprungen()
    {
        var (locator, u, _) = Create();
        u.Variables["PATH"] = "/home/x/bin:/usr/bin";
        u.Programs["/home/x/bin/iperf3"] = "kein iperf";
        u.Programs["/usr/bin/iperf3"] = V322;

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal("/usr/bin/iperf3", status.Path);
    }

    [Fact]
    public async Task Windows_findet_Chocolatey_mit_exe_Endung()
    {
        var (locator, u, _) = Create(Platform.Windows);
        u.Variables["PATH"] = @"C:\Windows\system32;""C:\Tools""";
        u.Variables["ProgramData"] = @"C:\ProgramData";
        u.Programs[@"C:\ProgramData\chocolatey\bin\iperf3.exe"] = V322;

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal(@"C:\ProgramData\chocolatey\bin\iperf3.exe", status.Path);
    }

    [Fact]
    public async Task MacOS_findet_Homebrew()
    {
        var (locator, u, _) = Create(Platform.MacOS);
        u.Programs["/opt/homebrew/bin/iperf3"] = V322;

        var status = await locator.CheckAsync(TestContext.Current.CancellationToken);

        Assert.Equal("/opt/homebrew/bin/iperf3", status.Path);
    }

    [Fact]
    public async Task Gueltiger_Pfad_wird_uebernommen_und_gespeichert()
    {
        var (locator, u, s) = Create();
        u.Programs["/opt/iperf/iperf3"] = V322;

        var status = await locator.AcceptPathAsync("/opt/iperf/iperf3", TestContext.Current.CancellationToken);

        Assert.Equal(IperfState.Ready, status.State);
        Assert.Equal("/opt/iperf/iperf3", s.Settings.IperfPath);
        Assert.Equal(1, s.Saved);
    }

    [Fact]
    public async Task Ungueltiger_Pfad_wird_nicht_gespeichert()
    {
        var (locator, u, s) = Create();
        u.Programs["/tmp/foo"] = "irgendwas";

        var status = await locator.AcceptPathAsync("/tmp/foo", TestContext.Current.CancellationToken);

        Assert.Equal(IperfState.InvalidPath, status.State);
        Assert.Null(s.Settings.IperfPath);
        Assert.Equal(0, s.Saved);
    }
}
