using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public class IperfArgumentsTests
{
    private static readonly IperfVersion NewEntry = new(3, 22, 1);
    private static readonly IperfVersion Alt = new(3, 16, 0);

    [Fact]
    public void Standard_TCP_mit_json_stream()
    {
        var args = IperfArguments.Create(new TestConfig { Host = "192.168.0.165" }, NewEntry);
        Assert.Equal(["-c", "192.168.0.165", "-p", "5201", "-t", "10", "-i", "1", "--connect-timeout", "5000", "--json-stream"], args);
    }

    [Fact]
    public void Alte_Version_nutzt_forceflush()
    {
        var args = IperfArguments.Create(new TestConfig { Host = "h" }, Alt);
        Assert.Contains("--forceflush", args);
        Assert.DoesNotContain("--json-stream", args);
    }

    [Fact]
    public void Sehr_alte_Version_ohne_connect_timeout() =>
        Assert.DoesNotContain("--connect-timeout", IperfArguments.Create(new TestConfig { Host = "h" }, new IperfVersion(3, 1, 7)));

    [Fact]
    public void Alle_Optionen()
    {
        var c = new TestConfig
        {
            Host = " h ", Port = 5999, DurationSeconds = 30, Streams = 4, Protocol = Protocol.Udp,
            UdpBitsPerSecond = 50_000_000, Bidirectional = true, PacketSize = 1400,
        };
        Assert.Equal(
            ["-c", "h", "-p", "5999", "-t", "30", "-i", "1", "-P", "4", "-u", "-b", "50000000", "--bidir", "-l", "1400", "--connect-timeout", "5000", "--json-stream"],
            IperfArguments.Create(c, NewEntry));
    }

    [Theory]
    [InlineData("", 5201, 10, 1, false, false)]
    [InlineData("h", 0, 10, 1, false, false)]
    [InlineData("h", 5201, 0, 1, false, false)]
    [InlineData("h", 5201, 10, 0, false, false)]
    [InlineData("h", 5201, 10, 1, true, true)]
    [InlineData("mit leerzeichen", 5201, 10, 1, false, false)]
    public void Ungueltige_Konfiguration_meldet_Fehler(string host, int port, int duration, int streams, bool rev, bool bidir) =>
        Assert.NotEmpty(IperfArguments.Validate(
            new TestConfig { Host = host, Port = port, DurationSeconds = duration, Streams = streams, Reverse = rev, Bidirectional = bidir }, NewEntry));

    [Fact]
    public void Bidir_braucht_37()
    {
        var h = Assert.Single(IperfArguments.Validate(new TestConfig { Host = "h", Bidirectional = true }, new IperfVersion(3, 6, 0)));
        Assert.Equal("PruefenBidirVersion", h.Key);
        Assert.Equal(["3.7"], h.Values);
    }

    [Fact]
    public void Gueltige_Konfiguration_ohne_Fehler() =>
        Assert.Empty(IperfArguments.Validate(new TestConfig { Host = "server.local" }, NewEntry));
}
