using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>
/// Liest die Ausgabe von <c>--json-stream</c> (ab iperf3 3.17): eine JSON-ParseLine je Ereignis,
/// z. B. <c>{"event":"interval","data":{...}}</c>.
/// </summary>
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
            var wurzel = doc.RootElement;
            if (!wurzel.TryGetProperty("event", out var ev))
                return null;
            wurzel.TryGetProperty("data", out var data);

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
            // Unvollständige oder fremde ParseLine ignorieren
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
            Reverse = !_reverse && !bidirectional,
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

    /// <summary>Hängt die Einzelwerte der Streams an, die zur selben Seite wie die Summe gehören.</summary>
    private static Measurement WithStreams(Measurement parsePoint, JsonElement summe, JsonElement data)
    {
        if (!data.TryGetProperty("streams", out var streams) || streams.ValueKind != JsonValueKind.Array)
            return parsePoint;
        var seite = summe.TryGetProperty("sender", out var s) ? s.ValueKind == JsonValueKind.True : (bool?)null;
        var values = streams.EnumerateArray()
            .Where(st => seite is null || (st.TryGetProperty("sender", out var x) && (x.ValueKind == JsonValueKind.True) == seite))
            .Select(st => Number(st, "bits_per_second"))
            .ToList();
        return values.Count > 1 && values.All(v => v.HasValue)
            ? parsePoint with { StreamBits = values.Select(v => v!.Value).ToList() }
            : parsePoint;
    }

    private CompletedEvent End(JsonElement data)
    {
        var points = new List<Measurement>();

        // "sum_received" = tatsächlich angekommen (bei UDP mit Jitter/Loss), Retransmits aus "sum_sent".
        // Das Feld "sender" ist in der Summary uneinheitlich, daher Direction aus dem Testmodus.
        var haupt = _reverse != serverSide ? Direction.Receive : Direction.Send;
        var gegen = haupt == Direction.Send ? Direction.Receive : Direction.Send;
        foreach (var (receive, gesendet, direction) in new[]
                 {
                     ("sum_received", "sum_sent", haupt),
                     ("sum_received_bidir_reverse", "sum_sent_bidir_reverse", gegen),
                 })
        {
            var localSender = serverSide && direction == Direction.Send;
            var key = localSender ? gesendet : receive;
            if (!data.TryGetProperty(key, out var e) || Number(e, "bits_per_second") is null)
                continue;
            var p = ParsePoint(e, "seconds") with { Direction = direction };
            if (!serverSide && data.TryGetProperty(gesendet, out var s) && s.TryGetProperty("retransmits", out var r))
                p = p with { Retransmits = r.GetInt32() };
            if (localSender)
                p = p with { JitterMs = null, LossPercent = null };
            points.Add(p);
        }

        // Ältere Versionen liefern bei UDP nur "sum"
        if (points.Count == 0 && data.TryGetProperty("sum", out var udp) && Number(udp, "bits_per_second") is not null)
            points.Add(ParsePoint(udp, "seconds") with { Direction = haupt });

        return new CompletedEvent(points);
    }

    /// <summary>Liest einen Summenblock; Direction aus "sender" (true = dieser Host sendet).</summary>
    private Measurement ParsePoint(JsonElement s, string zeitFeld)
    {
        var sender = s.TryGetProperty("sender", out var snd) ? snd.ValueKind == JsonValueKind.True : _reverse == serverSide;
        return new Measurement(Number(s, zeitFeld) ?? 0, Number(s, "bits_per_second") ?? 0)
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
