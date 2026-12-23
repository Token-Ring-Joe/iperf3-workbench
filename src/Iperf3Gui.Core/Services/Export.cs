using System.Globalization;
using System.Text;
using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Exportiert einen Testlauf als CSV oder JSON.</summary>
public static class Export
{
    /// <summary>
    /// CSV mit einer ParseLine je Measurement. Trennzeichen und Dezimalzeichen folgen der Kultur
    /// (deutsch: „;“ und „,“), damit Excel/LibreOffice die Spalten direkt erkennt.
    /// </summary>
    public static string ToCsv(TestResult e, CultureInfo? kultur = null)
    {
        kultur ??= CultureInfo.CurrentCulture;
        var t = kultur.TextInfo.ListSeparator;
        string Number(double? w, string format) => w?.ToString(format, kultur) ?? "";

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(t, "Sekunde", "Richtung", "Mbit/s", "Retransmits", "Jitter (ms)", "Verlust (%)"));
        foreach (var p in e.Points.OrderBy(p => p.Second).ThenBy(p => p.Direction))
        {
            sb.AppendLine(string.Join(t,
                Number(p.Second, "0.###"),
                p.Direction == Direction.Send ? "Senden" : "Empfangen",
                Number(p.MbitPerSecond, "0.##"),
                p.Retransmits?.ToString(kultur) ?? "",
                Number(p.JitterMs, "0.###"),
                Number(p.LossPercent, "0.##")));
        }
        return sb.ToString();
    }

    /// <summary>Kompletter Lauf als eingerücktes JSON (gleiches Format wie im History).</summary>
    public static string ToJson(TestResult e) => JsonSerializer.Serialize(e, JsonHistoryStore.JsonOptions);

    /// <summary>FileName ohne Endung, z. B. „iperf3_2026-12-12_1320_192.0.2.1“.</summary>
    public static string FileName(TestResult e)
    {
        var host = string.Concat(e.Configuration.Host.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ':' ? '_' : c));
        return $"iperf3_{e.Timestamp:yyyy-MM-dd_HHmm}_{host}";
    }
}
