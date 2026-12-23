using System.Text.RegularExpressions;

namespace Iperf3Gui.Core.Models;

/// <summary>Version of the installed iperf3 executable, parsed from <c>iperf3 --version</c>.</summary>
public sealed partial record IperfVersion(int Major, int Minor, int Patch) : IComparable<IperfVersion>
{
    /// <summary>First version supporting live JSON stream output.</summary>
    public static readonly IperfVersion JsonStreamSince = new(3, 17, 0);

    /// <summary>First version supporting bidirectional tests.</summary>
    public static readonly IperfVersion BidirSince = new(3, 7, 0);

    /// <summary>First version supporting the connection timeout argument.</summary>
    public static readonly IperfVersion ConnectTimeoutSince = new(3, 2, 0);

    /// <summary>Show an outdated-version warning for earlier releases.</summary>
    public static readonly IperfVersion Recommended = JsonStreamSince;

    public bool SupportsJsonStream => this >= JsonStreamSince;
    public bool SupportsBidir => this >= BidirSince;
    public bool SupportsConnectTimeout => this >= ConnectTimeoutSince;

    // Typical first line: "iperf 3.16 (cJSON 1.7.15)" or "iperf 3.17.1 (cJSON 1.7.15)".
    [GeneratedRegex(@"^\s*iperf\s+(?<maj>\d+)\.(?<min>\d+)(?:\.(?<pat>\d+))?", RegexOptions.Multiline)]
    private static partial Regex VersionPattern();

    /// <summary>Parse the version reported by <c>iperf3 --version</c>.</summary>
    /// <returns><c>null</c> for unrecognized output.</returns>
    public static IperfVersion? Parse(string? output)
    {
        if (string.IsNullOrWhiteSpace(output))
            return null;

        var m = VersionPattern().Match(output);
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

    /// <summary>Format the version like iperf3, omitting a zero patch number.</summary>
    public override string ToString() => Patch == 0 ? $"{Major}.{Minor}" : $"{Major}.{Minor}.{Patch}";
}
