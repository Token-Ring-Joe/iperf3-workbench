using Iperf3Gui.Core.Models;
using Iperf3Gui.Core.Services;

namespace Iperf3Gui.Core.Tests;

public class TextParserTests
{
    /// <summary>Lässt eine Testdatei zeilenweise durch den Parser laufen.</summary>
    internal static List<IperfEvent> Parse(IIperfParser parser, string filePath) =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Testdaten", filePath))
            .Select(parser.ParseLine).OfType<IperfEvent>().ToList();

    [Fact]
    public void Tcp_316_liefert_drei_Intervalle_und_Ende()
    {
        var e = Parse(new TextParser(), "3.16/tcp.txt");

        Assert.IsType<ConnectedEvent>(e[0]);
        var points = e.OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();
        Assert.Equal([1d, 2d, 3d], points.Select(p => p.Second));
        Assert.Equal(20.5e9, points[0].BitsPerSecond, 1);
        Assert.Equal([0, 4, 6], points.Select(p => p.Retransmits ?? -1));
        Assert.All(points, p => Assert.Equal(Direction.Send, p.Direction));

        var end = Assert.IsType<CompletedEvent>(e[^1]);
        var summe = Assert.Single(end.Summary);
        Assert.Equal(19.4e9, summe.BitsPerSecond, 1);
        Assert.Equal(10, summe.Retransmits);
    }

    [Fact]
    public void Udp_316_hat_Jitter_und_Verlust_in_der_Zusammenfassung()
    {
        var e = Parse(new TextParser(), "3.16/udp.txt");

        var points = e.OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();
        Assert.Equal(3, points.Count);
        Assert.Equal(9.96e6, points[1].BitsPerSecond, 1);
        Assert.All(points, p => Assert.Null(p.Retransmits)); // Datagramm-Zähler ist kein Retransmit

        var summe = Assert.Single(Assert.IsType<CompletedEvent>(e[^1]).Summary);
        Assert.Equal(0.031, summe.JitterMs);
        Assert.Equal(0, summe.LossPercent);
    }

    [Theory]
    [InlineData("3.16/fehler-nicht-erreichbar.txt", ErrorKind.Unreachable)]
    [InlineData("3.16/fehler-belegt.txt", ErrorKind.ServerBusy)]
    public void Fehler_316_werden_erkannt(string filePath, ErrorKind kind)
    {
        var f = Assert.IsType<ErrorEvent>(Assert.Single(Parse(new TextParser(), filePath)));
        Assert.Equal(kind, f.Kind);
        Assert.DoesNotContain("iperf3: error", f.Message);
    }

    [Fact]
    public void Parallel_nutzt_nur_Summenzeilen()
    {
        var p = new TextParser();
        string[] zeilen =
        [
            "[  5] local 10.0.0.2 port 1 connected to 10.0.0.1 port 5201",
            "[  7] local 10.0.0.2 port 2 connected to 10.0.0.1 port 5201",
            "[  5]   0.00-1.00   sec  56.0 MBytes   470 Mbits/sec    0    300 KBytes",
            "[  7]   0.00-1.00   sec  56.0 MBytes   470 Mbits/sec    1    300 KBytes",
            "[SUM]   0.00-1.00   sec   112 MBytes   940 Mbits/sec    1",
        ];
        var points = zeilen.Select(p.ParseLine).OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();

        var parsePoint = Assert.Single(points);
        Assert.Equal(940e6, parsePoint.BitsPerSecond, 1);
        Assert.Equal(1, parsePoint.Retransmits);
    }

    [Fact]
    public void Bidir_trennt_Richtungen()
    {
        var p = new TextParser();
        string[] zeilen =
        [
            "[  5] local 10.0.0.2 port 1 connected to 10.0.0.1 port 5201",
            "[  7] local 10.0.0.2 port 2 connected to 10.0.0.1 port 5201",
            "[  5][TX-C]   0.00-1.00   sec  50.0 MBytes   419 Mbits/sec    2    200 KBytes",
            "[  7][RX-C]   0.00-1.00   sec  60.0 MBytes   503 Mbits/sec",
        ];
        var points = zeilen.Select(p.ParseLine).OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();

        Assert.Equal([Direction.Send, Direction.Receive], points.Select(x => x.Direction));
        Assert.Equal(503e6, points[1].BitsPerSecond, 1);
    }

    [Fact]
    public void Reverse_markiert_Empfangen()
    {
        var p = new TextParser();
        p.ParseLine("Reverse mode, remote host 10.0.0.1 is sending");
        p.ParseLine("[  5] local 10.0.0.2 port 1 connected to 10.0.0.1 port 5201");
        var e = Assert.IsType<IntervalEvent>(p.ParseLine("[  5]   0.00-1.00   sec   112 MBytes   941 Mbits/sec"));
        Assert.Equal(Direction.Receive, e.Points[0].Direction);
    }

    [Theory]
    [InlineData("3.16/tcp-parallel.txt", 68.3e9)]
    [InlineData("3.16/udp-parallel.txt", 20.1e6)]
    public void Parallel_316_liefert_alle_Intervalle(string filePath, double summeBits)
    {
        // Echte Aufnahme mit -P: Die Trennlinie steht hier nach jedem Interval
        var e = Parse(new TextParser(), filePath);

        var points = e.OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();
        Assert.Equal([1d, 2d, 3d], points.Select(p => p.Second));
        var summe = Assert.Single(Assert.IsType<CompletedEvent>(e[^1]).Summary);
        Assert.Equal(summeBits, summe.BitsPerSecond, 1);
    }

    [Fact]
    public void Parallel_bidir_316_liefert_beide_Richtungen_je_Intervall()
    {
        var e = Parse(new TextParser(), "3.16/tcp-parallel-bidir.txt");

        var points = e.OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();
        Assert.Equal(6, points.Count);
        Assert.Equal(3, points.Count(p => p.Direction == Direction.Send));
        Assert.Equal(47.1e9, points[0].BitsPerSecond, 1);
        Assert.Equal(2, Assert.IsType<CompletedEvent>(e[^1]).Summary.Count);
    }

    [Fact]
    public void Parallel_316_liefert_Werte_je_Stream()
    {
        var points = Parse(new TextParser(), "3.16/tcp-parallel.txt").OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();

        Assert.All(points, p => Assert.Equal(3, p.StreamBits!.Count));
        // Einzelwerte ergeben (gerundet) die Summe
        Assert.All(points, p => Assert.InRange(p.StreamBits!.Sum() / p.BitsPerSecond, 0.98, 1.02));
    }

    [Fact]
    public void Parallel_bidir_316_trennt_Streams_je_Richtung()
    {
        var points = Parse(new TextParser(), "3.16/tcp-parallel-bidir.txt").OfType<IntervalEvent>().SelectMany(i => i.Points).ToList();

        var erster = points[0];
        Assert.Equal(Direction.Send, erster.Direction);
        Assert.Equal([23.4e9, 23.7e9], erster.StreamBits!);
        Assert.Equal([24.0e9, 24.4e9], points[1].StreamBits!);
    }

    [Fact]
    public void Einzelner_Stream_hat_keine_Streamwerte()
    {
        var points = Parse(new TextParser(), "3.16/tcp.txt").OfType<IntervalEvent>().SelectMany(i => i.Points);
        Assert.All(points, p => Assert.Null(p.StreamBits));
    }
}
