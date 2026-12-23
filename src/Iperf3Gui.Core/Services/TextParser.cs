using System.Globalization;
using System.Text.RegularExpressions;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Parse human-readable iperf3 output with --forceflush for versions without JSON streaming.</summary>
public sealed partial class TextParser : IIperfParser
{
    private int _streams;
    private bool _connected;
    private bool _reverse;
    private bool _udp;
    private readonly List<Measurement> _end = [];

    // Example single-stream and aggregate interval lines.
    // "[  5]   0.00-1.00   sec  2.38 GBytes  20.5 Gbits/sec    0    767 KBytes"
    // "[SUM][RX-C]   1.00-2.00   sec  ..."
    [GeneratedRegex(@"^\[\s*(?<id>\d+|SUM)\](?:\[(?<role>TX|RX)-[CS]\])?\s+(?<from>[\d.]+)-\s*(?<to>[\d.]+)\s+sec\s+[\d.]+\s+\S*Bytes\s+(?<rate>[\d.]+)\s+(?<unit>[KMGT]?)bits/sec(?<rest>.*)$")]
    private static partial Regex IntervalPattern();

    // UDP receiver example: "0.031 ms  0/115 (0%)".
    [GeneratedRegex(@"(?<jitter>[\d.]+)\s+ms\s+\d+/\d+\s+\((?<loss>[\d.eE+-]+)%\)")]
    private static partial Regex UdpPattern();

    // TCP sender example: "    4    767 KBytes" for retransmissions and congestion window.
    [GeneratedRegex(@"^\s+(?<retr>\d+)(?:\s+[\d.]+\s+\S*Bytes)?\s*(?:sender)?\s*$")]
    private static partial Regex RetransmitPattern();

    public IperfEvent? ParseLine(string parseLine)
    {
        if (parseLine.Contains("error - ", StringComparison.Ordinal))
            return ErrorEvent.FromText(parseLine);

        if (parseLine.StartsWith("Reverse mode", StringComparison.Ordinal))
            _reverse = true;

        // The UDP header identifies the value after throughput as a datagram count.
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

        // Use the sum line for parallel streams; otherwise use the single stream per direction.
        var isAggregate = m.Groups["id"].Value == "SUM";
        var bidir = m.Groups["role"].Success;
        var streamsPerDirection = bidir ? Math.Max(1, _streams / 2) : _streams;
        var multiple = streamsPerDirection > 1;
        var point = ParsePoint(m, bidir);

        // Identify summaries from sender and receiver suffixes, because separator lines also occur between parallel intervals.
        var rest = m.Groups["rest"].Value;
        if (rest.Contains("sender", StringComparison.Ordinal) || rest.Contains("receiver", StringComparison.Ordinal))
        {
            if (isAggregate != multiple)
                return null;
            // Use receiver throughput and retransmissions from the sender line.
            if (rest.Contains("receiver", StringComparison.Ordinal))
                _end.Add(point);
            else if (point.Retransmits is not null)
                _summaryRetransmits[point.Direction] = point.Retransmits.Value;
            ApplySummaryRetransmits();
            return null;
        }

        if (multiple && !isAggregate)
        {
            // Cache the individual stream value for the following aggregate line.
            if (!_streamValues.TryGetValue(point.Direction, out var streamRates))
                _streamValues[point.Direction] = streamRates = [];
            streamRates.Add(point.BitsPerSecond);
            return null;
        }
        if (isAggregate != multiple)
            return null;

        if (multiple && _streamValues.Remove(point.Direction, out var values) && values.Count > 1)
            point = point with { StreamBits = values };

        return new IntervalEvent([point]);
    }

    private readonly Dictionary<Direction, int> _summaryRetransmits = [];
    private readonly Dictionary<Direction, List<double>> _streamValues = [];

    /// <summary>Apply sender retransmissions to receiver summary measurements.</summary>
    private void ApplySummaryRetransmits()
    {
        for (var i = 0; i < _end.Count; i++)
            if (_summaryRetransmits.TryGetValue(_end[i].Direction, out var r))
                _end[i] = _end[i] with { Retransmits = r };
    }

    private Measurement ParsePoint(Match m, bool bidir)
    {
        var inv = CultureInfo.InvariantCulture;
        var factor = m.Groups["unit"].Value switch
        {
            "K" => 1e3, "M" => 1e6, "G" => 1e9, "T" => 1e12, _ => 1d,
        };
        var direction = bidir
            ? (m.Groups["role"].Value == "TX" ? Direction.Send : Direction.Receive)
            : (_reverse ? Direction.Receive : Direction.Send);

        var rest = m.Groups["rest"].Value;
        var udp = UdpPattern().Match(rest);
        var retr = RetransmitPattern().Match(rest);

        return new Measurement(double.Parse(m.Groups["to"].Value, inv), double.Parse(m.Groups["rate"].Value, inv) * factor)
        {
            Direction = direction,
            JitterMs = udp.Success ? double.Parse(udp.Groups["jitter"].Value, inv) : null,
            LossPercent = udp.Success ? double.Parse(udp.Groups["loss"].Value, inv) : null,
            Retransmits = !_udp && retr.Success ? int.Parse(retr.Groups["retr"].Value, inv) : null,
        };
    }
}
