using System.Text.RegularExpressions;

namespace Iperf3Gui.Core.Models;

/// <summary>
/// Version eines installierten iperf3, gelesen aus <c>iperf3 --version</c>.
/// </summary>
public sealed partial record IperfVersion(int Major, int Minor, int Patch) : IComparable<IperfVersion>
{
    /// <summary>Ab dieser Version gibt es <c>--json-stream</c> (Live-Values als JSON).</summary>
    public static readonly IperfVersion JsonStreamSince = new(3, 17, 0);

    /// <summary>Ab dieser Version gibt es <c>--bidir</c>.</summary>
    public static readonly IperfVersion BidirSince = new(3, 7, 0);

    /// <summary>Ab dieser Version gibt es <c>--connect-timeout</c>.</summary>
    public static readonly IperfVersion ConnectTimeoutSince = new(3, 2, 0);

    /// <summary>Empfohlene Mindestversion; darunter erscheint ein Warnhinweis.</summary>
    public static readonly IperfVersion Recommended = JsonStreamSince;

    public bool SupportsJsonStream => this >= JsonStreamSince;
    public bool SupportsBidir => this >= BidirSince;
    public bool SupportsConnectTimeout => this >= ConnectTimeoutSince;

    // Erste ParseLine z. B. "iperf 3.16 (cJSON 1.7.15)" oder "iperf 3.17.1 (cJSON 1.7.15)"
    [GeneratedRegex(@"^\s*iperf\s+(?<maj>\d+)\.(?<min>\d+)(?:\.(?<pat>\d+))?", RegexOptions.Multiline)]
    private static partial Regex VersionPattern();

    /// <summary>Liest die Version aus der Ausgabe von <c>iperf3 --version</c>.</summary>
    /// <returns><c>null</c>, wenn die Ausgabe nicht von iperf3 stammt.</returns>
    public static IperfVersion? Parse(string? ausgabe)
    {
        if (string.IsNullOrWhiteSpace(ausgabe))
            return null;

        var m = VersionPattern().Match(ausgabe);
        if (!m.Success || m.Groups["maj"].Value != "3")
            return null;

        var patch = m.Groups["pat"].Success ? int.Parse(m.Groups["pat"].Value) : 0;
        return new IperfVersion(3, int.Parse(m.Groups["min"].Value), patch);
    }

    public int CompareTo(IperfVersion? other) =>
        other is null ? 1 : (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));

    public static bool operator >=(IperfVersion a, IperfVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(IperfVersion a, IperfVersion b) => a.CompareTo(b) <= 0;
    public static bool operator >(IperfVersion a, IperfVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(IperfVersion a, IperfVersion b) => a.CompareTo(b) < 0;

    /// <summary>Kurzform wie bei iperf3: „3.16“, mit Patch nur wenn ungleich 0 („3.17.1“).</summary>
    public override string ToString() => Patch == 0 ? $"{Major}.{Minor}" : $"{Major}.{Minor}.{Patch}";
}
