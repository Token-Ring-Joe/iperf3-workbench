namespace Iperf3Gui.Core.Models;

/// <summary>Ein abgeschlossener Testlauf, wie er im History saved und exportiert wird.</summary>
public sealed record TestResult
{
    public Guid Id { get; init; } = Guid.NewGuid();

    /// <summary>Startzeitpunkt des Tests (lokale Zeit mit Offset).</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Zeitpunkt")]
    public DateTimeOffset Timestamp { get; init; }

    /// <summary>Eingestellte Testoptionen.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Konfiguration")]
    public TestConfig Configuration { get; init; } = new();

    /// <summary>Genutzte iperf3-Version in Kurzform, z. B. „3.22.1“.</summary>
    public string? IperfVersion { get; init; }

    /// <summary>Messwerte je Interval und Direction.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Punkte")]
    public IReadOnlyList<Measurement> Points { get; init; } = [];

    /// <summary>Summary am Testende je Direction.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Zusammenfassung")]
    public IReadOnlyList<Measurement> Summary { get; init; } = [];

    /// <summary>Durchschnitt einer Direction laut Summary; <c>null</c>, wenn nicht gemessen.</summary>
    public double? Average(Direction r) =>
        Summary.FirstOrDefault(p => p.Direction == r)?.BitsPerSecond;

    /// <summary>Kurzbeschreibung der Options, z. B. „TCP · Bidir“ oder „UDP · Reverse“.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string OptionsSummary
    {
        get
        {
            var teile = new List<string> { Configuration.Protocol == Protocol.Udp ? "UDP" : "TCP" };
            if (Configuration.IsServer) teile.Insert(0, "Server");
            if (Configuration.Reverse) teile.Add("Reverse");
            if (Configuration.Bidirectional) teile.Add("Bidir");
            if (Configuration.Streams > 1) teile.Add($"{Configuration.Streams} Streams");
            return string.Join(" · ", teile);
        }
    }
}
