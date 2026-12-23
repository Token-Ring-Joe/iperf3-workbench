using Iperf3Gui.ViewModels;

namespace Iperf3Gui.Tests;

public class ProfilesTests
{
    [Fact]
    public void ProfilesSaveLoadRenameAndDelete()
    {
        var settings = new FakeSettings();
        var config = new TestConfigViewModel(settings) { Host = "wan", Dscp = "EF", Streams = 4 };
        var profiles = new ProfilesViewModel(settings, config) { Name = "WAN" };
        profiles.SaveProfileCommand.Execute(null);
        Assert.Single(settings.Settings.Profiles);

        var reopened = new ProfilesViewModel(settings, config);
        config.Host = "other";
        reopened.Selected = "WAN";
        Assert.Equal("wan", config.Host);
        Assert.Equal("EF", config.Dscp);
        Assert.Equal(4, config.Streams);

        reopened.Name = "Branch";
        reopened.RenameProfileCommand.Execute(null);
        Assert.Equal("Branch", Assert.Single(settings.Settings.Profiles).Name);
        reopened.DeleteProfileCommand.Execute(null);
        Assert.Empty(settings.Settings.Profiles);
    }
}
