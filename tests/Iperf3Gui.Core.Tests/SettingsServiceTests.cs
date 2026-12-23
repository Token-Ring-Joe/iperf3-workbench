using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public sealed class SettingsServiceTests : IDisposable
{
    private readonly string _ordner = Path.Combine(Path.GetTempPath(), "iperf3gui-tests-" + Guid.NewGuid());
    private string FilePath => Path.Combine(_ordner, "under", "settings.json");

    public void Dispose()
    {
        if (Directory.Exists(_ordner))
            Directory.Delete(_ordner, recursive: true);
    }

    [Fact]
    public void SaveAndLoad()
    {
        var s = new JsonSettingsService(FilePath);
        s.Settings.IperfPath = "/usr/bin/iperf3";
        s.Save();

        Assert.Equal("/usr/bin/iperf3", new JsonSettingsService(FilePath).Settings.IperfPath);
    }

    [Fact]
    public void MissingSettingsFileUsesDefaults() =>
        Assert.Null(new JsonSettingsService(FilePath).Settings.IperfPath);

    [Fact]
    public void DamagedSettingsFileUsesDefaults()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, "{ kein json");
        Assert.Null(new JsonSettingsService(FilePath).Settings.IperfPath);
    }

    [Fact]
    public void ThemeAndLanguageArePersisted()
    {
        var s = new JsonSettingsService(FilePath);
        s.Settings.Theme = Iperf3Gui.Core.Models.ThemeChoice.Dark;
        s.Settings.Language = "en";
        s.Save();

        var geladen = new JsonSettingsService(FilePath).Settings;
        Assert.Equal(Iperf3Gui.Core.Models.ThemeChoice.Dark, geladen.Theme);
        Assert.Equal("en", geladen.Language);
    }
}
