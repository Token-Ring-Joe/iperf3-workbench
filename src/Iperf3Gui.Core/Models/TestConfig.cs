namespace Iperf3Gui.Core.Models;

public enum Protocol { Tcp, Udp }

/// <summary>Options for an iperf3 test.</summary>
public sealed record TestConfig
{
    public string Host { get; init; } = "";
    public int Port { get; init; } = 5201;
    [System.Text.Json.Serialization.JsonPropertyName("DauerSekunden")]
    public int DurationSeconds { get; init; } = 10;
    public int Streams { get; init; } = 1;
    [System.Text.Json.Serialization.JsonPropertyName("Protokoll")]
    public Protocol Protocol { get; init; } = Protocol.Tcp;

    /// <summary>Reverse client test, where the server sends and the client receives (<c>-R</c>).</summary>
    public bool Reverse { get; init; }

    /// <summary>Test both directions simultaneously (<c>--bidir</c>).</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Bidirektional")]
    public bool Bidirectional { get; init; }

    /// <summary>UDP target rate in bits per second. Use a higher default than the iperf3 default of 1 Mbit/s.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("UdpBitsProSekunde")]
    public long UdpBitsPerSecond { get; init; } = 100_000_000;

    /// <summary>Packet or buffer size in bytes (<c>-l</c>); <c>null</c> uses the iperf3 default.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("PaketGroesse")]
    public int? PacketSize { get; init; }
    public string? Dscp { get; init; }
    public int? Mss { get; init; }
    public int? WindowBytes { get; init; }
    public int? OmitSeconds { get; init; }
    public string? BindAddress { get; init; }
    public bool IsServer { get; init; }
}
