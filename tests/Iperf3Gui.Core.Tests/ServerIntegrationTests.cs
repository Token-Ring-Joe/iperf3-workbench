using System.Net;
using System.Net.Sockets;
using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

[Collection("Iperf process lifecycle")]
public class ServerIntegrationTests
{
    [Fact]
    public async Task ServerAcceptsSuccessiveRealClientsAndStops()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IPERF3_SERVER")), "Real iperf3 tests are disabled");
        var token = TestContext.Current.CancellationToken;
        var status = await new IperfLocator(new JsonSettingsService(Path.GetTempFileName()), new ProcessStarter(), new SystemEnvironment()).CheckAsync(token);
        Assert.True(status.Usable);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        var received = new List<ServerOutput>();
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(TimeSpan.FromSeconds(30));
        var runner = new IperfRunner();
        var server = Task.Run(async () =>
        {
            try
            {
                await foreach (var output in new IperfServerService(runner).ListenAsync(status.Path!, status.Version!, "127.0.0.1", port, cts.Token))
                    received.Add(output);
            }
            catch (OperationCanceledException) when (cts.IsCancellationRequested) { }
        }, token);

        try
        {
            await Task.Delay(750, token);
            foreach (var reverse in new[] { false, true })
            {
                var events = new List<IperfEvent>();
                var config = new TestConfig { Host = "127.0.0.1", Port = port, DurationSeconds = 2, Reverse = reverse };
                await foreach (var item in new IperfTestService(new IperfRunner()).StartAsync(status.Path!, status.Version!, config, token))
                    events.Add(item);
                Assert.True(events.LastOrDefault() is CompletedEvent, string.Join("\n", events));
            }
            await Task.Delay(250, token);
        }
        finally
        {
            await cts.CancelAsync();
            await server;
        }

        if (status.Version!.SupportsJsonStream)
        {
            var starts = received.Select(r => r.Event).OfType<ConnectedEvent>().ToList();
            var ends = received.Select(r => r.Event).OfType<CompletedEvent>().ToList();
            Assert.Equal(2, starts.Count);
            Assert.Equal(2, ends.Count);
            Assert.All(starts, s => Assert.Equal("127.0.0.1", s.IncomingConfiguration!.Host));
            Assert.False(starts[0].IncomingConfiguration!.Reverse);
            Assert.True(starts[1].IncomingConfiguration!.Reverse);
            var forward = Assert.Single(ends[0].Summary);
            var reverse = Assert.Single(ends[1].Summary);
            Assert.Equal(Direction.Receive, forward.Direction);
            Assert.Equal(Direction.Send, reverse.Direction);
            Assert.True(forward.BitsPerSecond > 0);
            Assert.True(reverse.BitsPerSecond > 0);
        }
        else
        {
            Assert.Equal(2, received.Count(r => r.Text.Contains("Accepted connection from")));
        }
        Assert.Equal(0, IperfRunner.RunningCount);
    }
}
