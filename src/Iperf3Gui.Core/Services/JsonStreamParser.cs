using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Parse line-delimited JSON events from iperf3 3.17 and later.</summary>
public sealed class JsonStreamParser(bool serverSide = false) : IIperfParser
{
    private bool _reverse;

    public IperfEvent? ParseLine(string parseLine)
    {
        if (string.IsNullOrWhiteSpace(parseLine) || parseLine[0] != '{')
            return parseLine.Contains("error - ", StringComparison.Ordinal) ? ErrorEvent.FromText(parseLine) : null;

        try
        {
            using var doc = JsonDocument.Parse(parseLine);
            var root = doc.RootElement;
            if (!root.TryGetProperty("event", out var ev))
                return null;
            root.TryGetProperty("data", out var data);

            return ev.GetString() switch
            {
                "start" => Start(data),
                "interval" => Interval(data),
                "end" => End(data),
                "error" => ErrorEvent.FromText(data.ValueKind == JsonValueKind.String ? data.GetString()! : data.ToString()),
                _ => null,
            };
        }
        catch (JsonException)
        {
            // Ignore incomplete or unrelated lines.
            return null;
        }
    }

    private ConnectedEvent Start(JsonElement data)
    {
        _reverse = false;
        data.TryGetProperty("test_start", out var ts);
        if (ts.ValueKind == JsonValueKind.Object && ts.TryGetProperty("reverse", out var r))
            _reverse = r.ValueKind == JsonValueKind.Number ? r.GetInt32() != 0 : r.ValueKind == JsonValueKind.True;
        var version = data.TryGetProperty("version", out var v) ? v.GetString() : null;
        if (!serverSide || ts.ValueKind != JsonValueKind.Object)
            return new ConnectedEvent(version);

        var connection = data.TryGetProperty("connected", out var connected) && connected.GetArrayLength() > 0
            ? connected[0] : default;
        bool bidirectional = Number(ts, "bidir") == 1;
        var config = new TestConfig
        {
            IsServer = true,
            Host = connection.ValueKind == JsonValueKind.Object && connection.TryGetProperty("remote_host", out var host) ? host.GetString() ?? "" : "",
            Port = connection.ValueKind == JsonValueKind.Object ? (int)(Number(connection, "local_port") ?? 5201) : 5201,
            DurationSeconds = Math.Max(1, (int)(Number(ts, "duration") ?? 10)),
            Streams = Math.Max(1, (int)(Number(ts, "num_streams") ?? 1)),
            Protocol = ts.TryGetProperty("protocol", out var protocol) && protocol.GetString() == "UDP" ? Protocol.Udp : Protocol.Tcp,
            Reverse = _reverse,
            Bidirectional = bidirectional,
            OmitSeconds = (int?)Number(ts, "omit"),
            PacketSize = (int?)Number(ts, "blksize"),
            UdpBitsPerSecond = (long)(Number(ts, "target_bitrate") ?? 0),
        };
        return new ConnectedEvent(version, config);
    }

    private IntervalEvent? Interval(JsonElement data)
    {
        var points = new List<Measurement>();
        foreach (var key in new[] { "sum", "sum_bidir_reverse" })
        {
            if (data.TryGetProperty(key, out var sum)
                && (!sum.TryGetProperty("omitted", out var omitted) || omitted.ValueKind != JsonValueKind.True)
                && Number(sum, "bits_per_second") is not null)
                points.Add(WithStreams(ParsePoint(sum, "end"), sum, data));
        }
        return points.Count > 0 ? new IntervalEvent(points) : null;
    }

    /// <summary>Attach individual stream measurements for the matching direction.</summary>
    private static Measurement WithStreams(Measurement point, JsonElement aggregate, JsonElement data)
    {
        if (!data.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
            return point;
        var senderSide = aggregate.TryGetProperty("sender", out var s) ? s.ValueKind == JsonValueKind.True : (bool?)null;
        var values = streams.EnumerateArray()
            .Where(st => senderSide is null || (st.TryGetProperty("sender", out var x) && (x.ValueKind == JsonValueKind.True) == senderSide))
            .Select(st => Number(st, "bits_per_second"))
            .ToList();
        return values.Count > 1 && values.All(v => v.HasValue)
            ? point with { StreamBits = values.Select(v => v!.Value).ToList() }
            : point;
    }

    private CompletedEvent End(JsonElement data)
    {
        var points = new List<Measurement>();

        // For clients use the receiver summary and the sender retransmissions. Server summaries use the local reporting direction because the remote fields may contain placeholders.
        var primary = _reverse != serverSide ? Direction.Receive : Direction.Send;
        var secondary = primary == Direction.Send ? Direction.Receive : Direction.Send;
        foreach (var (receive, sentKey, direction) in new[]
                 {
                     ("sum_received", "sum_sent", primary),
                     ("sum_received_bidir_reverse", "sum_sent_bidir_reverse", secondary),
                 })
        {
            var localSender = serverSide && direction == Direction.Send;
            var key = localSender ? sentKey : receive;
            if (!data.TryGetProperty(key, out var e) || Number(e, "bits_per_second") is null)
                continue;
            var p = ParsePoint(e, "seconds") with { Direction = direction };
            if (!serverSide && data.TryGetProperty(sentKey, out var s) && s.TryGetProperty("retransmits", out var r))
                p = p with { Retransmits = r.GetInt32() };
            if (localSender)
                p = p with { JitterMs = null, LossPercent = null };
            points.Add(p);
        }

        // Older UDP output sometimes contains only sum.
        if (points.Count == 0 && data.TryGetProperty("sum", out var udp) && Number(udp, "bits_per_second") is not null)
            points.Add(ParsePoint(udp, "seconds") with { Direction = primary });

        return new CompletedEvent(points);
    }

    /// <summary>Read a summary block; the sender flag identifies the local sending direction in interval data.</summary>
    private Measurement ParsePoint(JsonElement s, string timeField)
    {
        var sender = s.TryGetProperty("sender", out var snd) ? snd.ValueKind == JsonValueKind.True : _reverse == serverSide;
        return new Measurement(Number(s, timeField) ?? 0, Number(s, "bits_per_second") ?? 0)
        {
            Direction = sender ? Direction.Send : Direction.Receive,
            Retransmits = s.TryGetProperty("retransmits", out var r) ? r.GetInt32() : null,
            JitterMs = Number(s, "jitter_ms"),
            LossPercent = Number(s, "lost_percent"),
        };
    }

    private static double? Number(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;
}
