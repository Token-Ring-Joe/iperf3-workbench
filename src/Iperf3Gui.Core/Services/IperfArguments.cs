using System.Globalization;
using System.Text.RegularExpressions;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Übersetzt eine <see cref="TestConfig"/> in iperf3-Parameter und prüft sie vorher.</summary>
public static class IperfArguments
{
    /// <summary>So lange versucht iperf3, den Server zu erreichen.</summary>
    public static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Prüft die Eingaben. Liefert Textschlüssel (mit Werten) statt fertiger Texte, damit die
    /// Oberfläche sie in der eingestellten Language anzeigt; leer, wenn alles passt.
    /// </summary>
    public static IReadOnlyList<ValidationIssue> Validate(TestConfig c, IperfVersion version)
    {
        var fehler = new List<ValidationIssue>();
        if (string.IsNullOrWhiteSpace(c.Host) || c.Host.Any(char.IsWhiteSpace)) fehler.Add(new("PruefenHost"));
        if (c.Port is < 1 or > 65535) fehler.Add(new("PruefenPort"));
        if (c.DurationSeconds is < 1 or > 86_400) fehler.Add(new("PruefenDauer"));
        if (c.Streams is < 1 or > 128) fehler.Add(new("PruefenStreams"));
        if (c.Reverse && c.Bidirectional) fehler.Add(new("PruefenReverseBidir"));
        if (c.Bidirectional && !version.SupportsBidir) fehler.Add(new("PruefenBidirVersion", IperfVersion.BidirSince.ToString()));
        if (c.Protocol == Protocol.Udp && c.UdpBitsPerSecond <= 0) fehler.Add(new("PruefenUdpRate"));
        if (c.PacketSize is <= 0 or > 1_048_576) fehler.Add(new("PruefenPaketgroesse"));
        if (c.Dscp is { Length: > 0 } dscp && !ValidDscp(dscp)) fehler.Add(new("ValidateDscp"));
        if (c.Mss is not null && (c.Protocol != Protocol.Tcp || c.Mss is < 1 or > 9216)) fehler.Add(new("ValidateMss"));
        if (c.WindowBytes is <= 0) fehler.Add(new("ValidateWindow"));
        if (c.OmitSeconds is < 0 or > 60) fehler.Add(new("ValidateOmit"));
        if (c.BindAddress is { Length: > 0 } address && !ValidAddress(address)) fehler.Add(new("ValidateBind"));
        return fehler;
    }

    /// <summary>
    /// Baut die Argumentliste (einzeln, ohne Quoting-Probleme). Neuere Versionen liefern
    /// Live-JSON, ältere Text mit sofortigem Flush.
    /// </summary>
    public static string FormatCommand(string executable, IReadOnlyList<string> args, bool windows)
    {
        string Quote(string arg)
        {
            if (arg.Length > 0 && Regex.IsMatch(arg, @"^[a-zA-Z0-9_./:%@+,-]+$"))
                return arg;
            return windows ? "'" + arg.Replace("'", "''") + "'" : "'" + arg.Replace("'", "'\"'\"'") + "'";
        }
        var command = string.Join(" ", new[] { executable }.Concat(args).Select(Quote));
        return windows ? "& " + command : command;
    }

    private static bool ValidDscp(string dscp) =>
        int.TryParse(dscp, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? n is >= 0 and <= 63
            : Regex.IsMatch(dscp, @"^(CS[0-7]|AF[1-4][1-3]|EF|BE|LE|DF)$", RegexOptions.IgnoreCase);

    public static bool ValidAddress(string address) =>
        !string.IsNullOrWhiteSpace(address) && !address.Any(char.IsWhiteSpace) && !address.StartsWith('-');

    public static IReadOnlyList<string> Create(TestConfig c, IperfVersion version)
    {
        var inv = CultureInfo.InvariantCulture;
        var args = new List<string>
        {
            "-c", c.Host.Trim(),
            "-p", c.Port.ToString(inv),
            "-t", c.DurationSeconds.ToString(inv),
            "-i", "1",
        };

        if (c.Streams > 1) args.AddRange(["-P", c.Streams.ToString(inv)]);
        if (c.Protocol == Protocol.Udp) args.AddRange(["-u", "-b", c.UdpBitsPerSecond.ToString(inv)]);
        if (c.Reverse) args.Add("-R");
        if (c.Bidirectional) args.Add("--bidir");
        if (c.PacketSize is { } l) args.AddRange(["-l", l.ToString(inv)]);
        if (!string.IsNullOrWhiteSpace(c.Dscp)) args.AddRange(["--dscp", c.Dscp.ToLowerInvariant() switch { "be" or "df" => "0", "le" => "1", var value => value }]);
        if (c.Mss is { } mss) args.AddRange(["-M", mss.ToString(inv)]);
        if (c.WindowBytes is { } window) args.AddRange(["-w", window.ToString(inv)]);
        if (c.OmitSeconds is { } omit) args.AddRange(["-O", omit.ToString(inv)]);
        if (!string.IsNullOrWhiteSpace(c.BindAddress)) args.AddRange(["-B", c.BindAddress]);
        if (version.SupportsConnectTimeout)
            args.AddRange(["--connect-timeout", ((int)ConnectTimeout.TotalMilliseconds).ToString(inv)]);

        args.Add(version.SupportsJsonStream ? "--json-stream" : "--forceflush");
        return args;
    }
}

/// <summary>Result einer Eingabeprüfung: Textschlüssel und optionale Values für Platzhalter.</summary>
public sealed record ValidationIssue(string Key, params string[] Values);
