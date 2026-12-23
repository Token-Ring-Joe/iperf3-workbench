using System.Globalization;
using System.Text.RegularExpressions;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>
/// Liest die menschenlesbare Ausgabe (mit <c>--forceflush</c>) für iperf3-Versionen ohne <c>--json-stream</c>.
/// </summary>
public sealed partial class TextParser : IIperfParser
{
    private int _streams;
    private bool _connected;
    private bool _reverse;
    private bool _udp;
    private readonly List<Measurement> _end = [];

    // z. B. "[  5]   0.00-1.00   sec  2.38 GBytes  20.5 Gbits/sec    0    767 KBytes"
    //       "[SUM][RX-C]   1.00-2.00   sec  ..."
    [GeneratedRegex(@"^\[\s*(?<id>\d+|SUM)\](?:\[(?<rolle>TX|RX)-[CS]\])?\s+(?<von>[\d.]+)-\s*(?<bis>[\d.]+)\s+sec\s+[\d.]+\s+\S*Bytes\s+(?<rate>[\d.]+)\s+(?<einheit>[KMGT]?)bits/sec(?<rest>.*)$")]
    private static partial Regex IntervalPattern();

    // UDP-Empfänger: "0.031 ms  0/115 (0%)"
    [GeneratedRegex(@"(?<jitter>[\d.]+)\s+ms\s+\d+/\d+\s+\((?<loss>[\d.eE+-]+)%\)")]
    private static partial Regex UdpPattern();

    // TCP-Sender: "    4    767 KBytes" (Retr, Cwnd) oder in der Summary nur Retr
    [GeneratedRegex(@"^\s+(?<retr>\d+)(?:\s+[\d.]+\s+\S*Bytes)?\s*(?:sender)?\s*$")]
    private static partial Regex RetransmitPattern();

    public IperfEvent? ParseLine(string parseLine)
    {
        if (parseLine.Contains("error - ", StringComparison.Ordinal))
            return ErrorEvent.FromText(parseLine);

        if (parseLine.StartsWith("Reverse mode", StringComparison.Ordinal))
            _reverse = true;

        // Kopfzeile verrät das Protocol: bei UDP ist die Number hinter der Rate ein Datagramm-Zähler
        if (parseLine.StartsWith("[ ID]", StringComparison.Ordinal) && parseLine.Contains("Datagrams", StringComparison.Ordinal))
            _udp = true;

        if (parseLine.Contains(" connected to ", StringComparison.Ordinal))
        {
            _streams++;
            if (!_connected)
            {
                _connected = true;
                return new ConnectedEvent(null);
            }
            return null;
        }

        if (parseLine.StartsWith("iperf Done", StringComparison.Ordinal))
            return new CompletedEvent(_end.ToList());

        if (parseLine.Contains("(omitted)", StringComparison.Ordinal)) return null;

        var m = IntervalPattern().Match(parseLine);
        if (!m.Success)
            return null;

        // Bei mehreren Streams zählt die Summenzeile, sonst die ParseLine des einzigen Streams.
        // Bei Bidirectional gibt es je Direction einen Stream.
        var istSumme = m.Groups["id"].Value == "SUM";
        var bidir = m.Groups["rolle"].Success;
        var streamsJeRichtung = bidir ? Math.Max(1, _streams / 2) : _streams;
        var mehrere = streamsJeRichtung > 1;
        var parsePoint = ParsePoint(m, bidir);

        // Summary an "sender"/"receiver" erkennen: Die Trennlinie "- - -" steht bei mehreren Streams
        // auch zwischen den Intervallen und taugt daher nicht als Merkmal.
        var rest = m.Groups["rest"].Value;
        if (rest.Contains("sender", StringComparison.Ordinal) || rest.Contains("receiver", StringComparison.Ordinal))
        {
            if (istSumme != mehrere)
                return null;
            // Empfängerzeile zählt (tatsächlich angekommen), Retransmits stehen in der Senderzeile
            if (rest.Contains("receiver", StringComparison.Ordinal))
                _end.Add(parsePoint);
            else if (parsePoint.Retransmits is not null)
                _summaryRetransmits[parsePoint.Direction] = parsePoint.Retransmits.Value;
            ApplySummaryRetransmits();
            return null;
        }

        if (mehrere && !istSumme)
        {
            // Einzelwert merken, die folgende Summenzeile derselben Direction nimmt ihn mit
            if (!_streamValues.TryGetValue(parsePoint.Direction, out var liste))
                _streamValues[parsePoint.Direction] = liste = [];
            liste.Add(parsePoint.BitsPerSecond);
            return null;
        }
        if (istSumme != mehrere)
            return null;

        if (mehrere && _streamValues.Remove(parsePoint.Direction, out var values) && values.Count > 1)
            parsePoint = parsePoint with { StreamBits = values };

        return new IntervalEvent([parsePoint]);
    }

    private readonly Dictionary<Direction, int> _summaryRetransmits = [];
    private readonly Dictionary<Direction, List<double>> _streamValues = [];

    /// <summary>Überträgt Retransmits der Senderzeilen auf die Empfängerzeilen der Summary.</summary>
    private void ApplySummaryRetransmits()
    {
        for (var i = 0; i < _end.Count; i++)
            if (_summaryRetransmits.TryGetValue(_end[i].Direction, out var r))
                _end[i] = _end[i] with { Retransmits = r };
    }

    private Measurement ParsePoint(Match m, bool bidir)
    {
        var inv = CultureInfo.InvariantCulture;
        var faktor = m.Groups["einheit"].Value switch
        {
            "K" => 1e3, "M" => 1e6, "G" => 1e9, "T" => 1e12, _ => 1d,
        };
        var direction = bidir
            ? (m.Groups["rolle"].Value == "TX" ? Direction.Send : Direction.Receive)
            : (_reverse ? Direction.Receive : Direction.Send);

        var rest = m.Groups["rest"].Value;
        var udp = UdpPattern().Match(rest);
        var retr = RetransmitPattern().Match(rest);

        return new Measurement(double.Parse(m.Groups["bis"].Value, inv), double.Parse(m.Groups["rate"].Value, inv) * faktor)
        {
            Direction = direction,
            JitterMs = udp.Success ? double.Parse(udp.Groups["jitter"].Value, inv) : null,
            LossPercent = udp.Success ? double.Parse(udp.Groups["loss"].Value, inv) : null,
            Retransmits = !_udp && retr.Success ? int.Parse(retr.Groups["retr"].Value, inv) : null,
        };
    }
}
