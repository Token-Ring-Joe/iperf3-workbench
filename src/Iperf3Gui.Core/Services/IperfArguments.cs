using System.Globalization;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Übersetzt eine <see cref="TestConfig"/> in iperf3-Parameter und prüft sie vorher.</summary>
public static class IperfArguments
{
    /// <summary>So lange versucht iperf3, den Server zu erreichen.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Prüft die Eingaben. Liefert Textschlüssel (mit Werten) statt fertiger Texte, damit die
    /// Oberfläche sie in der eingestellten Language anzeigt; leer, wenn alles passt.
    /// </summary>
    public static IReadOnlyList<ValidationIssue> Validate(TestConfig c, IperfVersion version)
    {
        var fehler = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(c.Host) || c.Host.Any(char.IsWhiteSpace)) fehler.Add(new("PruefenHost"));
        if (c.Port is < 1 or > 65535) fehler.Add(new("PruefenPort"));
        if (c.DurationSeconds is < 1 or > 86_400) fehler.Add(new("PruefenDauer"));
        if (c.Streams is < 1 or > 128) fehler.Add(new("PruefenStreams"));
        if (c.Reverse && c.Bidirectional) fehler.Add(new("PruefenReverseBidir"));
        if (c.Bidirectional && !version.SupportsBidir) fehler.Add(new("PruefenBidirVersion", IperfVersion.BidirSince.ToString()));
        if (c.Protocol == Protocol.Udp && c.UdpBitsPerSecond <= 0) fehler.Add(new("PruefenUdpRate"));
        if (c.PacketSize is <= 0 or > 1_048_576) fehler.Add(new("PruefenPaketgroesse"));
        return fehler;
    }

    /// <summary>
    /// Baut die Argumentliste (einzeln, ohne Quoting-Probleme). Neuere Versionen liefern
    /// Live-JSON, ältere Text mit sofortigem Flush.
    /// </summary>
    public static IReadOnlyList<string> Create(TestConfig c, IperfVersion version)
    {
        var inv = CultureInfo.InvariantCulture;
        var args = new List<string>
        {
            "-c", c.Host.Trim(),
            "-p", c.Port.ToString(inv),
            "-t", c.DurationSeconds.ToString(inv),
            "-i", "1",
        };

        if (c.Streams > 1) args.AddRange(["-P", c.Streams.ToString(inv)]);
        if (c.Protocol == Protocol.Udp) args.AddRange(["-u", "-b", c.UdpBitsPerSecond.ToString(inv)]);
        if (c.Reverse) args.Add("-R");
        if (c.Bidirectional) args.Add("--bidir");
        if (c.PacketSize is { } l) args.AddRange(["-l", l.ToString(inv)]);
        if (version.SupportsConnectTimeout)
            args.AddRange(["--connect-timeout", ((int)ConnectTimeout.TotalMilliseconds).ToString(inv)]);

        args.Add(version.SupportsJsonStream ? "--json-stream" : "--forceflush");
        return args;
    }
}

/// <summary>Result einer Eingabeprüfung: Textschlüssel und optionale Values für Platzhalter.</summary>
public sealed record ValidationIssue(string Key, params string[] Values);
