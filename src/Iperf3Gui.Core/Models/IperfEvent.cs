namespace Iperf3Gui.Core.Models;

/// <summary>Kind eines Fehlers, damit die Oberfläche passend reagieren kann.</summary>
public enum ErrorKind
{
    /// <summary>Server nicht erreichbar (Verbindung abgelehnt, kein Weg zum Host).</summary>
    Unreachable,

    /// <summary>Hostname lässt sich nicht auflösen.</summary>
    UnknownHost,

    /// <summary>Keine Antwort in der erwarteten Zeit (Verbindungsaufbau oder stille Verbindung).</summary>
    Timeout,

    /// <summary>Server bedient gerade einen anderen Test; erneuter Versuch sinnvoll.</summary>
    ServerBusy,

    /// <summary>Verbindung brach während des Tests ab.</summary>
    Disconnected,

    /// <summary>iperf3 hat sich ohne Result und ohne Fehlermeldung beendet; Exit-Code in der Message.</summary>
    UnexpectedExit,

    /// <summary>Vom Nutzer stopped.</summary>
    Stopped,

    /// <summary>Sonstiger Fehler; Originaltext steht in der Message.</summary>
    Other,
}

/// <summary>Ein Ereignis aus der laufenden iperf3-Ausgabe.</summary>
public abstract record IperfEvent;

/// <summary>Verbindung zum Server steht.</summary>
public sealed record ConnectedEvent(string? ServerVersion, TestConfig? IncomingConfiguration = null) : IperfEvent;

/// <summary>Neue Messwerte eines Intervalls (bei Bidirectional zwei Points).</summary>
public sealed record IntervalEvent(IReadOnlyList<Measurement> Points) : IperfEvent;

/// <summary>Summary am Testende, je Direction aus Sicht des Empfängers.</summary>
public sealed record CompletedEvent(IReadOnlyList<Measurement> Summary) : IperfEvent;

/// <summary>Test ist mit Fehler beendet.</summary>
public sealed record ErrorEvent(ErrorKind Kind, string Message) : IperfEvent
{
    /// <summary>Ordnet einen iperf3-ErrorText einer <see cref="ErrorKind"/> zu.</summary>
    public static ErrorEvent FromText(string text)
    {
        var t = text.Trim();
        // Präfix "iperf3: error - " remove, der Rest ist die eigentliche Message
        var i = t.IndexOf("error - ", StringComparison.OrdinalIgnoreCase);
        if (i >= 0) t = t[(i + 8)..].Trim();

        var klein = t.ToLowerInvariant();
        bool Hat(params string[] teile) => teile.Any(klein.Contains);

        // Reihenfolge wichtig: "unable to connect … Operation now in progress" ist ein Timeout
        var kind =
            Hat("server is busy") ? ErrorKind.ServerBusy :
            Hat("unable to resolve", "name or service not known", "nodename nor servname",
                "no address associated", "no such host", "temporary failure in name resolution") ? ErrorKind.UnknownHost :
            Hat("operation now in progress", "timed out", "timeout") ? ErrorKind.Timeout :
            Hat("unable to connect", "no route to host", "network is unreachable", "connection refused") ? ErrorKind.Unreachable :
            Hat("control socket has closed", "connection reset", "broken pipe") ? ErrorKind.Disconnected :
            ErrorKind.Other;
        return new ErrorEvent(kind, t);
    }
}
