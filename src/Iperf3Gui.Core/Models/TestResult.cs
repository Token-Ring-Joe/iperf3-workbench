namespace Iperf3Gui.Core.Models;

/// <summary>A completed test run stored in history and available for export.</summary>
public sealed record TestResult
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Test start time with the local offset.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Zeitpunkt")]
    public DateTimeOffset Timestamp { get; init; }

    /// <summary>Configuration used for the test.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Konfiguration")]
    public TestConfig Configuration { get; init; } = new();

    /// <summary>Version of iperf3 used for the test.</summary>
    public string? IperfVersion { get; init; }

    /// <summary>Measurements by interval and direction.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Punkte")]
    public IReadOnlyList<Measurement> Points { get; init; } = [];

    /// <summary>Final summary by direction.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Zusammenfassung")]
    public IReadOnlyList<Measurement> Summary { get; init; } = [];

    /// <summary>Reported summary throughput in a direction, or <c>null</c> when unavailable.</summary>
    public double? Average(Direction r) =>
        Summary.FirstOrDefault(p => p.Direction == r)?.BitsPerSecond;

    /// <summary>Short description of the test options.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string OptionsSummary
    {
        get
        {
            var parts = new List<string> { Configuration.Protocol == Protocol.Udp ? "UDP" : "TCP" };
            if (Configuration.IsServer) parts.Insert(0, "Server");
            if (Configuration.Reverse) parts.Add("Reverse");
            if (Configuration.Bidirectional) parts.Add("Bidir");
            if (Configuration.Streams > 1) parts.Add($"{Configuration.Streams} Streams");
            return string.Join(" · ", parts);
        }
    }
}
