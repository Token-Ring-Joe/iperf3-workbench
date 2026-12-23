using System.Globalization;
using System.Text;
using System.Text.Json;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Export a test run to CSV or JSON.</summary>
public static class Export
{
    /// <summary>One CSV row per measurement, using the current culture list separator and decimal formatting for spreadsheet compatibility.</summary>
    public static string ToCsv(TestResult e, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        var t = culture.TextInfo.ListSeparator;
        string Number(double? w, string format) => w?.ToString(format, culture) ?? "";

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(t, "Sekunde", "Richtung", "Mbit/s", "Retransmits", "Jitter (ms)", "Verlust (%)"));
        foreach (var p in e.Points.OrderBy(p => p.Second).ThenBy(p => p.Direction))
        {
            sb.AppendLine(string.Join(t,
                Number(p.Second, "0.###"),
                p.Direction == Direction.Send ? "Senden" : "Empfangen",
                Number(p.MbitPerSecond, "0.##"),
                p.Retransmits?.ToString(culture) ?? "",
                Number(p.JitterMs, "0.###"),
                Number(p.LossPercent, "0.##")));
        }
        return sb.ToString();
    }

    /// <summary>Serialize the complete run as indented JSON using the history format.</summary>
    public static string ToJson(TestResult e) => JsonSerializer.Serialize(e, JsonHistoryStore.JsonOptions);

    /// <summary>File name without extension, including test time and host.</summary>
    public static string FileName(TestResult e)
    {
        var host = string.Concat(e.Configuration.Host.Select(c => Path.GetInvalidFileNameChars().Contains(c) || c == ':' ? '_' : c));
        return $"iperf3_{e.Timestamp:yyyy-MM-dd_HHmm}_{host}";
    }
}
