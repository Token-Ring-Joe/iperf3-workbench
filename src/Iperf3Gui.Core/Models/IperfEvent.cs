namespace Iperf3Gui.Core.Models;

/// <summary>Error categories used to show appropriate UI messages.</summary>
public enum ErrorKind
{
    /// <summary>Server unreachable, for example connection refused or no route to host.</summary>
    Unreachable,

    /// <summary>Host name resolution failed.</summary>
    UnknownHost,

    /// <summary>The connection did not respond within the expected time.</summary>
    Timeout,

    /// <summary>The server is running another test and a retry may succeed.</summary>
    ServerBusy,

    /// <summary>The connection failed during the test.</summary>
    Disconnected,

    /// <summary>iperf3 exited without a result or error message. The exit code is in the message.</summary>
    UnexpectedExit,

    /// <summary>Stopped by the user.</summary>
    Stopped,

    /// <summary>Other error with the original iperf3 message.</summary>
    Other,
}

/// <summary>An event parsed from live iperf3 output.</summary>
public abstract record IperfEvent;

/// <summary>The connection to the server was established.</summary>
public sealed record ConnectedEvent(string? ServerVersion, TestConfig? IncomingConfiguration = null) : IperfEvent;

/// <summary>New interval measurements, with two directions in a bidirectional run.</summary>
public sealed record IntervalEvent(IReadOnlyList<Measurement> Points) : IperfEvent;

/// <summary>Final measurements by direction, using the values available at the reporting host.</summary>
public sealed record CompletedEvent(IReadOnlyList<Measurement> Summary) : IperfEvent;

/// <summary>Test terminated with an error.</summary>
public sealed record ErrorEvent(ErrorKind Kind, string Message) : IperfEvent
{
    /// <summary>Map the iperf3 message to an <see cref="ErrorKind"/>.</summary>
    public static ErrorEvent FromText(string text)
    {
        var t = text.Trim();
        // Strip the iperf3 error prefix to retain the original message.
        var i = t.IndexOf("error - ", StringComparison.OrdinalIgnoreCase);
        if (i >= 0) t = t[(i + 8)..].Trim();

        var lower = t.ToLowerInvariant();
        bool Has(params string[] parts) => parts.Any(lower.Contains);

        // Check timeout messages before the more general unable-to-connect category.
        var kind =
            Has("server is busy") ? ErrorKind.ServerBusy :
            Has("unable to resolve", "name or service not known", "nodename nor servname",
                "no address associated", "no such host", "temporary failure in name resolution") ? ErrorKind.UnknownHost :
            Has("operation now in progress", "timed out", "timeout") ? ErrorKind.Timeout :
            Has("unable to connect", "no route to host", "network is unreachable", "connection refused") ? ErrorKind.Unreachable :
            Has("control socket has closed", "connection reset", "broken pipe") ? ErrorKind.Disconnected :
            ErrorKind.Other;
        return new ErrorEvent(kind, t);
    }
}
