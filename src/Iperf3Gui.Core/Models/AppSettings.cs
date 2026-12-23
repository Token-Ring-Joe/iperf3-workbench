namespace Iperf3Gui.Core.Models;

/// <summary>Dauerhaft gespeicherte Settings der Anwendung.</summary>
public sealed class AppSettings
{
    /// <summary>Vom Nutzer gewählter Path zu iperf3; <c>null</c> = automatisch suchen.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("IperfPfad")]
    public string? IperfPath { get; set; }

    /// <summary>
    /// iperf3-Version, für die der Hinweis „outdated“ bestätigt wurde. Bei einer anderen
    /// Version erscheint der Hinweis erneut.
    /// </summary>
    [System.Text.Json.Serialization.JsonPropertyName("VeraltetBestaetigtFuerVersion")]
    public string? AcknowledgedOldVersion { get; set; }

    /// <summary>Zuletzt genutzte Testeinstellungen (Host, Options), beim Start wiederhergestellt.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("LetzteKonfiguration")]
    public TestConfig? LastConfiguration { get; set; }

    /// <summary>Darstellung: System, Light oder Dark.</summary>
    public ThemeChoice Theme { get; set; } = ThemeChoice.System;

    /// <summary>Language der Oberfläche („de“, „en“); <c>null</c> = Systemsprache.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("Sprache")]
    public string? Language { get; set; }

    /// <summary>Einzellinien je Stream im Chart zeigen.</summary>
    [System.Text.Json.Serialization.JsonPropertyName("StreamsZeigen")]
    public bool ShowStreams { get; set; }

    public List<TestProfile> Profiles { get; set; } = [];
}

/// <summary>Wahl der Darstellung.</summary>
public enum ThemeChoice { System, Light, Dark }
