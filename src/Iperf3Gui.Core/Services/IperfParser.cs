using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Services;

/// <summary>Convert iperf3 output lines into events.</summary>
public interface IIperfParser
{
    /// <summary>Parse an output line into an event, or return <c>null</c>.</summary>
    IperfEvent? ParseLine(string parseLine);
}

public static class IperfParser
{
    /// <summary>Select the parser for JSON stream or text output.</summary>
    public static IIperfParser Create(bool jsonStream) => jsonStream ? new JsonStreamParser() : new TextParser();
}
