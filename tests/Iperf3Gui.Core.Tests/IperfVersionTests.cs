using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Tests;

public class IperfVersionTests
{
    [Fact]
    public void ParsesRealLinux316Version()
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Testdaten", "version-3.16-linux.txt"));
        var v = IperfVersion.Parse(text);

        Assert.Equal(new IperfVersion(3, 16, 0), v);
        Assert.False(v!.SupportsJsonStream);
        Assert.True(v.SupportsBidir);
    }

    [Theory]
    [InlineData("iperf 3.17.1 (cJSON 1.7.15)", 3, 17, 1)]
    [InlineData("iperf 3.22.1 (cJSON 1.7.15)\nWindows ...", 3, 22, 1)]
    [InlineData("iperf 3.1.3", 3, 1, 3)]
    [InlineData("iperf 3.16+ (cJSON 1.7.15)", 3, 16, 0)]
    public void VersionVariantsAreRecognized(string text, int maj, int min, int pat) =>
        Assert.Equal(new IperfVersion(maj, min, pat), IperfVersion.Parse(text));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("iperf version 2.1.9 (14 March 2023) pthreads")] // iperf2 ist nicht kompatibel
    [InlineData("bash: iperf3: command not found")]
    public void UnrecognizedVersionReturnsNull(string? text) => Assert.Null(IperfVersion.Parse(text));

    [Fact]
    public void VersionThresholdsAreCorrect()
    {
        Assert.True(new IperfVersion(3, 17, 0).SupportsJsonStream);
        Assert.False(new IperfVersion(3, 6, 9).SupportsBidir);
        Assert.True(new IperfVersion(3, 7, 0).SupportsBidir);
        Assert.True(new IperfVersion(3, 10, 0) > new IperfVersion(3, 9, 5));
    }
}
