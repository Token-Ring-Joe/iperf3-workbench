namespace Iperf3Gui.Core.Models;

/// <summary>Persistent application settings.</summary>
public sealed class AppSettings
{
    /// <summary>User-selected iperf3 path; <c>null</c> enables automatic detection.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("IperfPfad")]
    public string? IperfPath { get; set; }

    /// <summary>The iperf3 version whose outdated warning was acknowledged. Show it again if the installed version changes.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("VeraltetBestaetigtFuerVersion")]
    public string? AcknowledgedOldVersion { get; set; }

    /// <summary>Most recently used test configuration, restored at startup.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("LetzteKonfiguration")]
    public TestConfig? LastConfiguration { get; set; }

    /// <summary>Theme preference: system, light or dark.</summary>
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    /// <summary>UI language; <c>null</c> follows the system language.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Sprache")]
    public string? Language { get; set; }

    /// <summary>Show individual stream lines on the chart.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("StreamsZeigen")]
    public bool ShowStreams { get; set; }

    public List<TestProfile> Profiles { get; set; } = [];
}

/// <summary>Theme selection.</summary>
public enum ThemeChoice { System, Light, Dark }
