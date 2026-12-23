using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

/// <summary>Tests mit echten Ausgaben von iperf3 3.22.1 (Client und Server im LAN, anonymisiert).</summary>
public class JsonStreamParserTests
{
    private static List<IperfEvent> Parse(string filePath) =>
        TextParserTests.Parse(new JsonStreamParser(), "3.22.1/" + filePath);

    private static List<Measurement> Intervals(List<IperfEvent> e) =>
        e.OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();

    [Fact]
    public void Tcp_liefert_Version_drei_Intervalle_und_Ende()
    {
        var e = Parse("tcp.jsonl");

        Assert.Equal("iperf 3.22.1", Assert.IsType<ConnectedEvent>(e[0]).ServerVersion);
        var points = Intervals(e);
        Assert.Equal(3, points.Count);
        Assert.Equal(739_443_581.8, points[0].BitsPerSecond, 1);
        Assert.Equal(1.001151, points[0].Second, 6);
        Assert.All(points, p => { Assert.Equal(Direction.Send, p.Direction); Assert.Equal(0, p.Retransmits); });

        var end = Assert.Single(Assert.IsType<CompletedEvent>(e[^1]).Summary);
        Assert.Equal(768_435_429.8, end.BitsPerSecond, 1);
        Assert.Equal(0, end.Retransmits);
    }

    [Fact]
    public void Parallel_nutzt_Summe_aller_Streams()
    {
        var points = Intervals(Parse("tcp-parallel.jsonl"));
        Assert.Equal(3, points.Count);
        Assert.Equal(821_697_351.5, points[0].BitsPerSecond, 1);
    }

    [Fact]
    public void Reverse_ist_Empfangen()
    {
        var e = Parse("tcp-reverse.jsonl");
        Assert.All(Intervals(e), p => Assert.Equal(Direction.Receive, p.Direction));
        var end = Assert.Single(Assert.IsType<CompletedEvent>(e[^1]).Summary);
        Assert.Equal(Direction.Receive, end.Direction);
        Assert.Equal(816_169_063.9, end.BitsPerSecond, 1);
    }

    [Fact]
    public void Bidir_liefert_beide_Richtungen_je_Intervall()
    {
        var e = Parse("tcp-bidir.jsonl");

        var intervals = e.OfType<IntervalEvent>().ToList();
        Assert.Equal(3, intervals.Count);
        Assert.All(intervals, i => Assert.Equal([Direction.Send, Direction.Receive], i.Points.Select(p => p.Direction)));
        Assert.Equal(57, intervals[2].Points[0].Retransmits);

        var end = Assert.IsType<CompletedEvent>(e[^1]).Summary;
        Assert.Equal([Direction.Send, Direction.Receive], end.Select(p => p.Direction));
        Assert.Equal(57, end[0].Retransmits);
        Assert.Equal(643_852_059.5, end[1].BitsPerSecond, 1);
    }

    [Fact]
    public void Udp_Sender_hat_live_keinen_Jitter_aber_in_der_Zusammenfassung()
    {
        var e = Parse("udp.jsonl");
        Assert.All(Intervals(e), p => { Assert.Null(p.JitterMs); Assert.Null(p.Retransmits); });

        var end = Assert.Single(Assert.IsType<CompletedEvent>(e[^1]).Summary);
        Assert.Equal(Direction.Send, end.Direction);
        Assert.Equal(0.1208, end.JitterMs!.Value, 4);
        Assert.Equal(0, end.LossPercent);
    }

    [Fact]
    public void Udp_Reverse_hat_Jitter_und_Verlust_live()
    {
        var points = Intervals(Parse("udp-reverse.jsonl"));
        Assert.All(points, p =>
        {
            Assert.Equal(Direction.Receive, p.Direction);
            Assert.NotNull(p.JitterMs);
            Assert.Equal(0, p.LossPercent);
        });
        Assert.Equal(1.0551, points[0].JitterMs!.Value, 4);
    }

    [Theory]
    [InlineData("fehler-belegt.jsonl", ErrorKind.ServerBusy)]
    [InlineData("fehler-nicht-erreichbar.jsonl", ErrorKind.Unreachable)]
    public void Fehler_kommen_vor_dem_leeren_Ende(string filePath, ErrorKind kind)
    {
        var e = Parse(filePath);
        Assert.Equal(kind, Assert.IsType<ErrorEvent>(e[0]).Kind);
    }

    [Fact]
    public void Textausgabe_322_wird_auch_gelesen()
    {
        var e = TextParserTests.Parse(new TextParser(), "3.22.1/tcp.txt");
        Assert.Equal([853e6, 845e6, 873e6], Intervals(e).Select(p => p.BitsPerSecond));
        Assert.Equal(846e6, Assert.Single(Assert.IsType<CompletedEvent>(e[^1]).Summary).BitsPerSecond);
    }

    [Fact]
    public void Parallel_liefert_Werte_je_Stream()
    {
        var points = Parse("tcp-parallel.jsonl").OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();

        Assert.All(points, p => Assert.Equal(2, p.StreamBits!.Count));
        Assert.Equal(376261925, points[0].StreamBits![0], 0);
        Assert.All(points, p => Assert.InRange(p.StreamBits!.Sum() / p.BitsPerSecond, 0.999, 1.001));
    }

    [Fact]
    public void Bidir_mit_einem_Stream_je_Richtung_hat_keine_Streamwerte()
    {
        var points = Parse("tcp-bidir.jsonl").OfType<IntervalEvent>().SelectMany(i => i.Points);
        Assert.All(points, p => Assert.Null(p.StreamBits));
    }
}
