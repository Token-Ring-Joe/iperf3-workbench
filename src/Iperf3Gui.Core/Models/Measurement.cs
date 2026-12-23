namespace Iperf3Gui.Core.Models;

/// <summary>Direction relative to the host running the application.</summary>
public enum Direction
{
    /// <summary>The local host sends data.</summary>
    [System.Text.Json.Serialization.JsonStringEnumMemberName("Senden")]
    Send,

    /// <summary>The local host receives data.</summary>
    [System.Text.Json.Serialization.JsonStringEnumMemberName("Empfangen")]
    Receive,
}

/// <summary>A measurement aggregated across parallel streams in an iperf3 interval.</summary>
/// <param name="Second">Interval end in seconds since the test began.</param>
/// <param name="BitsPerSecond">Measured throughput in bits per second.</param>
public sealed record Measurement([property: System.Text.Json.Serialization.JsonPropertyName("Sekunde")] double Second, [property: System.Text.Json.Serialization.JsonPropertyName("BitsProSekunde")] double BitsPerSecond)
{
    /// <summary>Throughput in decimal Mbit/s.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("MbitProSekunde")]
    public double MbitPerSecond => BitsPerSecond / 1_000_000d;

    [System.Text.Json.Serialization.JsonPropertyName("Richtung")]
    public Direction Direction { get; init; } = Direction.Send;

    /// <summary>TCP retransmissions reported by the sender.</summary>
    public int? Retransmits { get; init; }

    /// <summary>UDP jitter in milliseconds, reported by the receiver.</summary>
    public double? JitterMs { get; init; }

    /// <summary>UDP packet loss percentage, reported by the receiver.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("VerlustProzent")]
    public double? LossPercent { get; init; }

    /// <summary>Per-stream throughput in bits per second, in iperf3 order, when multiple streams are available.</summary>
    public IReadOnlyList<double>? StreamBits { get; init; }
}
