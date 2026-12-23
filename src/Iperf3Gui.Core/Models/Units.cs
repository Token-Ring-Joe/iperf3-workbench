using System.Globalization;

namespace Iperf3Gui.Core.Models;

/// <summary>Format rates and times for display.</summary>
public static class Units
{
    /// <summary>Choose decimal units matching iperf3 and show three significant digits for readability.</summary>
    public static string Rate(double bitsPerSecond, CultureInfo? culture = null)
    {
        culture ??= CultureInfo.CurrentCulture;
        (double value, string unit) = Math.Abs(bitsPerSecond) switch
        {
            >= 1e9 => (bitsPerSecond / 1e9, "Gbit/s"),
            >= 1e6 => (bitsPerSecond / 1e6, "Mbit/s"),
            >= 1e3 => (bitsPerSecond / 1e3, "kbit/s"),
            _ => (bitsPerSecond, "bit/s"),
        };
        var format = Math.Abs(value) >= 100 ? "0" : Math.Abs(value) >= 10 ? "0.0" : "0.00";
        return value.ToString(format, culture) + " " + unit;
    }

    /// <summary>Milliseconds.</summary>
    public static string Milliseconds(double ms, CultureInfo? culture = null) =>
        ms.ToString("0.00", culture ?? CultureInfo.CurrentCulture) + " ms";

    /// <summary>Percentage.</summary>
    public static string Percent(double p, CultureInfo? culture = null) =>
        p.ToString("0.#", culture ?? CultureInfo.CurrentCulture) + " %";
}
