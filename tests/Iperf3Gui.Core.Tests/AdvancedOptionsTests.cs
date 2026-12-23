using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public class AdvancedOptionsTests
{
    [Fact]
    public void AdvancedArgumentsArePassedVerbatim()
    {
        var config = new TestConfig
        {
            Host = "127.0.0.1", Dscp = "EF", Mss = 1400, WindowBytes = 65536,
            OmitSeconds = 1, BindAddress = "127.0.0.1"
        };
        var version = new IperfVersion(3, 20, 0);
        Assert.Empty(IperfArguments.Validate(config, version));
        Assert.Equal(["-c", "127.0.0.1", "-p", "5201", "-t", "10", "-i", "1",
            "--dscp", "ef", "-M", "1400", "-w", "65536", "-O", "1", "-B", "127.0.0.1",
            "--connect-timeout", "5000", "--json-stream"], IperfArguments.Create(config, version));
    }

    [Fact]
    public void InvalidAdvancedValuesAreRejected()
    {
        var config = new TestConfig
        {
            Host = "server", Dscp = "64", Mss = 0, WindowBytes = -1,
            OmitSeconds = 61, BindAddress = "two words"
        };
        Assert.Equal(5, IperfArguments.Validate(config, IperfVersion.Recommended).Count);
    }

    [Fact]
    public void CapabilityProbeMatchesWholeOptions()
    {
        var capabilities = AdvancedCapabilities.FromHelp("--bind-dev device\n --dscp val\n -O, --omit N");
        Assert.Equal(new AdvancedCapabilities(true, false, false, true, false), capabilities);
    }

    [Fact]
    public void CommandLineQuotesArguments()
    {
        Assert.Equal("'path with space' 'a\"b' '-x;other'",
            IperfArguments.FormatCommand("path with space", ["a\"b", "-x;other"], false));
        Assert.Equal("& 'C:\\Program Files\\iperf3.exe' 'a''b'",
            IperfArguments.FormatCommand("C:\\Program Files\\iperf3.exe", ["a'b"], true));
    }

    [Fact]
    public void MissingAndOmittedMeasurementsDoNotCreateZeroSamples()
    {
        var parser = new JsonStreamParser();
        Assert.Null(parser.ParseLine("""{"event":"interval","data":{"sum":{"end":1,"omitted":true,"bits_per_second":100}}}"""));
        Assert.Null(parser.ParseLine("""{"event":"interval","data":{"sum":{"end":1}}}"""));
        var interval = Assert.IsType<IntervalEvent>(parser.ParseLine("""{"event":"interval","data":{"sum":{"end":1,"bits_per_second":0}}}"""));
        var point = Assert.Single(interval.Points);
        Assert.Equal(0, point.BitsPerSecond);
        Assert.Null(point.Retransmits);
    }
}
