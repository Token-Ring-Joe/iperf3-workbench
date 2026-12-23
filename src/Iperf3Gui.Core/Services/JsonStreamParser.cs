using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>
/// Liest die Ausgabe von <c>--json-stream</c> (ab iperf3 3.17): eine JSON-ParseLine je Ereignis,
/// z. B. <c>{"event":"interval","data":{...}}</c>.
/// </summary>
public sealed class JsonStreamParser : IIperfParser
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
        if (data.TryGetProperty("test_start", out var ts) && ts.TryGetProperty("reverse", out var r))
            _reverse = r.ValueKind == JsonValueKind.Number ? r.GetInt32() != 0 : r.ValueKind == JsonValueKind.True;

        return new ConnectedEvent(data.TryGetProperty("version", out var v) ? v.GetString() : null);
    }

    private IntervalEvent? Interval(JsonElement data)
    {
        var points = new List<Measurement>();
        if (data.TryGetProperty("sum", out var sum)) points.Add(WithStreams(ParsePoint(sum, "end"), sum, data));
        if (data.TryGetProperty("sum_bidir_reverse", out var rev)) points.Add(WithStreams(ParsePoint(rev, "end"), rev, data));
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
            .Select(st => Number(st, "bits_per_second") ?? 0)
            .ToList();
        return values.Count > 1 ? parsePoint with { StreamBits = values } : parsePoint;
    }

    private CompletedEvent End(JsonElement data)
    {
        var points = new List<Measurement>();

        // "sum_received" = tatsächlich angekommen (bei UDP mit Jitter/Loss), Retransmits aus "sum_sent".
        // Das Feld "sender" ist in der Summary uneinheitlich, daher Direction aus dem Testmodus.
        var haupt = _reverse ? Direction.Receive : Direction.Send;
        var gegen = _reverse ? Direction.Send : Direction.Receive;
        foreach (var (receive, gesendet, direction) in new[]
                 {
                     ("sum_received", "sum_sent", haupt),
                     ("sum_received_bidir_reverse", "sum_sent_bidir_reverse", gegen),
                 })
        {
            if (!data.TryGetProperty(receive, out var e))
                continue;
            var p = ParsePoint(e, "seconds") with { Direction = direction };
            if (data.TryGetProperty(gesendet, out var s) && s.TryGetProperty("retransmits", out var r))
                p = p with { Retransmits = r.GetInt32() };
            points.Add(p);
        }

        // Ältere Versionen liefern bei UDP nur "sum"
        if (points.Count == 0 && data.TryGetProperty("sum", out var udp))
            points.Add(ParsePoint(udp, "seconds") with { Direction = haupt });

        return new CompletedEvent(points);
    }

    /// <summary>Liest einen Summenblock; Direction aus "sender" (true = dieser Host sendet).</summary>
    private Measurement ParsePoint(JsonElement s, string zeitFeld)
    {
        var sender = s.TryGetProperty("sender", out var snd) ? snd.ValueKind == JsonValueKind.True : !_reverse;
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
