using System.Globalization;

namespace Iperf3Gui.Core.Models;

/// <summary>Formatierung von Raten und Zeiten für die Anzeige.</summary>
public static class Units
{
    /// <summary>
    /// Rate mit passender Einheit (Dezimal-Präfixe wie iperf3), z. B. „846 Mbit/s“ oder „1,25 Gbit/s“.
    /// Drei gültige Stellen, damit die Number ruhig bleibt.
    /// </summary>
    public static string Rate(double bitsPerSecond, CultureInfo? kultur = null)
    {
        kultur ??= CultureInfo.CurrentCulture;
        (double wert, string einheit) = Math.Abs(bitsPerSecond) switch
        {
            >= 1e9 => (bitsPerSecond / 1e9, "Gbit/s"),
            >= 1e6 => (bitsPerSecond / 1e6, "Mbit/s"),
            >= 1e3 => (bitsPerSecond / 1e3, "kbit/s"),
            _ => (bitsPerSecond, "bit/s"),
        };
        var format = Math.Abs(wert) >= 100 ? "0" : Math.Abs(wert) >= 10 ? "0.0" : "0.00";
        return wert.ToString(format, kultur) + " " + einheit;
    }

    /// <summary>Milliseconds, z. B. „1,05 ms“.</summary>
    public static string Milliseconds(double ms, CultureInfo? kultur = null) =>
        ms.ToString("0.00", kultur ?? CultureInfo.CurrentCulture) + " ms";

    /// <summary>Percent, z. B. „0,3 %“.</summary>
    public static string Percent(double p, CultureInfo? kultur = null) =>
        p.ToString("0.#", kultur ?? CultureInfo.CurrentCulture) + " %";
}
