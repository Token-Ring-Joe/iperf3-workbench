namespace Iperf3Gui.Core.Models;

/// <summary>Direction eines Messwerts aus Sicht des Clients.</summary>
public enum Direction
{
    /// <summary>Client sendet (Standard).</summary>
    [System.Text.Json.Serialization.JsonStringEnumMemberName("Senden")]
    Send,

    /// <summary>Client empfängt (Reverse oder Rückkanal bei Bidirectional).</summary>
    [System.Text.Json.Serialization.JsonStringEnumMemberName("Empfangen")]
    Receive,
}

/// <summary>
/// Ein Messwert eines iperf3-Intervalls (1 s), summiert über alle parallelen Streams.
/// </summary>
/// <param name="Second">End des Intervalls in Sekunden seit Teststart.</param>
/// <param name="BitsPerSecond">Gemessener Durchsatz in Bit/s.</param>
public sealed record Measurement([property: System.Text.Json.Serialization.JsonPropertyName("Sekunde")] double Second, [property: System.Text.Json.Serialization.JsonPropertyName("BitsProSekunde")] double BitsPerSecond)
{
    /// <summary>Durchsatz in Mbit/s (Dezimal-Präfix wie bei iperf3).</summary>
    [System.Text.Json.Serialization.JsonPropertyName("MbitProSekunde")]
    public double MbitPerSecond => BitsPerSecond / 1_000_000d;

    [System.Text.Json.Serialization.JsonPropertyName("Richtung")]
    public Direction Direction { get; init; } = Direction.Send;

    /// <summary>TCP: Neuübertragungen im Interval (nur auf Senderseite bekannt).</summary>
    public int? Retransmits { get; init; }

    /// <summary>UDP: Jitter in Milliseconds (nur auf Empfängerseite bekannt).</summary>
    public double? JitterMs { get; init; }

    /// <summary>UDP: verlorene Pakete in Percent (nur auf Empfängerseite bekannt).</summary>
    [System.Text.Json.Serialization.JsonPropertyName("VerlustProzent")]
    public double? LossPercent { get; init; }

    /// <summary>Durchsatz je Stream in Bit/s (Reihenfolge wie bei iperf3); nur bei mehreren Streams gesetzt.</summary>
    public IReadOnlyList<double>? StreamBits { get; init; }
}
