namespace Iperf3Gui.Core.Models;

public enum Protocol { Tcp, Udp }

/// <summary>Settings eines iperf3-Tests, so wie sie die Oberfläche liefert.</summary>
public sealed record TestConfig
{
    public string Host { get; init; } = "";
    public int Port { get; init; } = 5201;
    [System.Text.Json.Serialization.JsonPropertyName("DauerSekunden")]
    public int DurationSeconds { get; init; } = 10;
    public int Streams { get; init; } = 1;
    [System.Text.Json.Serialization.JsonPropertyName("Protokoll")]
    public Protocol Protocol { get; init; } = Protocol.Tcp;

    /// <summary>Server sendet, Client empfängt (<c>-R</c>).</summary>
    public bool Reverse { get; init; }

    /// <summary>Beide Richtungen gleichzeitig (<c>--bidir</c>).</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Bidirektional")]
    public bool Bidirectional { get; init; }

    /// <summary>UDP-Zielrate in Bit/s. iperf3 nimmt ohne Angabe nur 1 Mbit/s, daher vorbelegt.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("UdpBitsProSekunde")]
    public long UdpBitsPerSecond { get; init; } = 100_000_000;

    /// <summary>Puffer- bzw. Paketgröße in Byte (<c>-l</c>); <c>null</c> = iperf3-Standard.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("PaketGroesse")]
    public int? PacketSize { get; init; }
    public string? Dscp { get; init; }
    public int? Mss { get; init; }
    public int? WindowBytes { get; init; }
    public int? OmitSeconds { get; init; }
    public string? BindAddress { get; init; }
    public bool IsServer { get; init; }
}
