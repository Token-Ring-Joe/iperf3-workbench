using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

/// <summary>
/// Echter Lauf gegen einen iperf3-Server. Nur aktiv, wenn IPERF3_SERVER gesetzt ist
/// (z. B. <c>IPERF3_SERVER=127.0.0.1</c>), weil die CI keinen Server hat.
/// </summary>
public class IperfIntegrationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    public async Task Echter_Lauf_liefert_jede_Sekunde_einen_Messpunkt(int streams)
    {
        var server = Environment.GetEnvironmentVariable("IPERF3_SERVER");
        Assert.SkipWhen(string.IsNullOrEmpty(server), "IPERF3_SERVER nicht gesetzt");

        var umgebung = new SystemEnvironment();
        var status = await new IperfLocator(new JsonSettingsService(Path.GetTempFileName()), new ProcessStarter(), umgebung)
            .CheckAsync(TestContext.Current.CancellationToken);
        Assert.True(status.Usable, "iperf3 nicht gefunden");

        var ereignisse = new List<IperfEvent>();
        await foreach (var e in new IperfTestService(new IperfRunner())
            .StartAsync(status.Path!, status.Version!, new TestConfig { Host = server!, DurationSeconds = 3, Streams = streams }, TestContext.Current.CancellationToken))
            ereignisse.Add(e);

        Assert.IsType<ConnectedEvent>(ereignisse[0]);
        Assert.Equal(3, ereignisse.OfType<IntervalEvent>().Count());
        Assert.IsType<CompletedEvent>(ereignisse[^1]);
    }
}
