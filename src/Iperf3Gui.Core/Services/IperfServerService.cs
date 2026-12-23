using System.Globalization;
using System.Runtime.CompilerServices;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

public sealed record ServerOutput(string Text, IperfEvent? Event, bool IsError);

/// <summary>Owns one long-running iperf3 server process. Each incoming JSON test is parsed separately.</summary>
public sealed class IperfServerService(IIperfRunner runner)
{
    public static IReadOnlyList<string> CreateArguments(string address, int port, IperfVersion version)
    {
        var args = new List<string> { "-s", "-p", port.ToString(CultureInfo.InvariantCulture), "-i", "1", "--forceflush" };
        if (!string.IsNullOrWhiteSpace(address))
            args.AddRange(["-B", address.Trim()]);
        if (version.SupportsJsonStream)
            args.Add("--json-stream");
        return args;
    }

    public async IAsyncEnumerable<ServerOutput> ListenAsync(string path, IperfVersion version,
        string address, int port, [EnumeratorCancellation] CancellationToken ct = default)
    {
        if (port is < 1 or > 65535 || (!string.IsNullOrWhiteSpace(address) && !IperfArguments.ValidAddress(address.Trim())))
            throw new ArgumentException("Invalid server bind address or port.");

        var parser = new JsonStreamParser(serverSide: true);
        await foreach (var line in runner.RunAsync(path, CreateArguments(address, port, version), ct))
        {
            var parsed = line.IsStandardError || !version.SupportsJsonStream ? null : parser.ParseLine(line.Text);
            yield return new ServerOutput(line.Text, parsed, line.IsStandardError || parsed is ErrorEvent);
        }
    }
}
