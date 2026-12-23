using System.Runtime.CompilerServices;
using System.Text.Json;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

/// <summary>Real tests against the loopback server configured by CI or the developer.</summary>
[Collection("Iperf process lifecycle")]
public class IperfIntegrationTests
{
    [Theory]
    [InlineData(1, Protocol.Tcp, false, false)]
    [InlineData(3, Protocol.Tcp, false, false)]
    [InlineData(1, Protocol.Tcp, true, false)]
    [InlineData(2, Protocol.Tcp, false, true)]
    [InlineData(1, Protocol.Udp, false, false)]
    [InlineData(1, Protocol.Udp, true, false)]
    public async Task RealRunMatchesIperfOutput(int streams, Protocol protocol, bool reverse, bool bidirectional)
    {
        var server = Environment.GetEnvironmentVariable("IPERF3_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "IPERF3_SERVER is not set");
        var status = await Locate();
        Assert.SkipWhen(bidirectional && !status.Version!.SupportsBidir, "iperf3 does not support bidirectional mode");
        var config = new TestConfig
        {
            Host = server!, DurationSeconds = 3, Streams = streams, Protocol = protocol,
            Reverse = reverse, Bidirectional = bidirectional
        };
        await CompareRun(status, config);
    }

    [Fact]
    public async Task RealRunWithAdvancedOptionsOmitsWarmup()
    {
        var server = Environment.GetEnvironmentVariable("IPERF3_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "IPERF3_SERVER is not set");
        var status = await Locate();
        // MSS and socket buffers depend on the Windows community build and host socket settings.
        var config = new TestConfig
        {
            Host = server!, DurationSeconds = 2,
            Dscp = status.Advanced.Dscp ? "ef" : null,
            Mss = status.Advanced.Mss && OperatingSystem.IsLinux() ? 1400 : null,
            WindowBytes = status.Advanced.Window && OperatingSystem.IsLinux() ? 65536 : null,
            OmitSeconds = status.Advanced.Omit ? 1 : null,
            BindAddress = status.Advanced.Bind ? server : null
        };
        await CompareRun(status, config);
    }

    private static async Task<IperfStatus> Locate()
    {
        var status = await new IperfLocator(new JsonSettingsService(Path.GetTempFileName()), new ProcessStarter(), new SystemEnvironment())
            .CheckAsync(TestContext.Current.CancellationToken);
        Assert.True(status.Usable, "iperf3 was not found");
        return status;
    }

    private static async Task CompareRun(IperfStatus status, TestConfig config)
    {
        var runner = new RecordingRunner();
        var events = new List<IperfEvent>();
        await foreach (var item in new IperfTestService(runner)
            .StartAsync(status.Path!, status.Version!, config, TestContext.Current.CancellationToken))
            events.Add(item);

        Assert.True(events.FirstOrDefault() is ConnectedEvent, string.Join("\n", runner.Lines));
        var intervals = events.OfType<IntervalEvent>().SelectMany(e => e.Points).ToList();
        Assert.NotEmpty(intervals);
        Assert.True(events.LastOrDefault() is CompletedEvent, string.Join("\n", runner.Lines));
        var summary = ((CompletedEvent)events[^1]).Summary;
        Assert.NotEmpty(summary);
        if (!status.Version!.SupportsJsonStream) return;

        // Independently extract the fields from the exact same run's raw JSON.
        var expectedIntervals = new List<(double Rate, int? Retransmits, double? Jitter, double? Loss)>();
        foreach (var line in runner.Lines.Where(line => line.StartsWith('{')))
        {
            using var json = JsonDocument.Parse(line);
            var root = json.RootElement;
            var data = root.GetProperty("data");
            switch (root.GetProperty("event").GetString())
            {
                case "interval":
                    foreach (var key in new[] { "sum", "sum_bidir_reverse" })
                        if (data.TryGetProperty(key, out var interval) &&
                            (!interval.TryGetProperty("omitted", out var omitted) || !omitted.GetBoolean()))
                            expectedIntervals.Add(Metrics(interval, interval));
                    break;
                case "end":
                    var expectedSummary = new List<(double, int?, double?, double?)>();
                    foreach (var suffix in new[] { "", "_bidir_reverse" })
                        if (data.TryGetProperty("sum_received" + suffix, out var receive) &&
                            data.TryGetProperty("sum_sent" + suffix, out var send))
                            expectedSummary.Add(Metrics(receive, send));
                    Assert.Equal(expectedSummary, summary.Select(Values));
                    break;
            }
        }
        Assert.Equal(expectedIntervals, intervals.Select(Values));
    }

    private static (double, int?, double?, double?) Metrics(JsonElement rate, JsonElement sender) =>
        (rate.GetProperty("bits_per_second").GetDouble(),
            sender.TryGetProperty("retransmits", out var r) ? r.GetInt32() : null,
            rate.TryGetProperty("jitter_ms", out var j) ? j.GetDouble() : null,
            rate.TryGetProperty("lost_percent", out var l) ? l.GetDouble() : null);

    private static (double, int?, double?, double?) Values(Measurement p) =>
        (p.BitsPerSecond, p.Retransmits, p.JitterMs, p.LossPercent);

    private sealed class RecordingRunner : IIperfRunner
    {
        private readonly IperfRunner _runner = new();
        public List<string> Lines { get; } = [];
        public int? LastExitCode => _runner.LastExitCode;

        public async IAsyncEnumerable<OutputLine> RunAsync(string executable, IReadOnlyList<string> arguments,
            [EnumeratorCancellation] CancellationToken ct = default)
        {
            await foreach (var line in _runner.RunAsync(executable, arguments, ct))
            {
                Lines.Add(line.Text);
                yield return line;
            }
        }
    }
}
