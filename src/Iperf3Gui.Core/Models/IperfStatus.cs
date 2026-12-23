namespace Iperf3Gui.Core.Models;

/// <summary>Result der iperf3-Prüfung beim Start.</summary>
public enum IperfState
{
    /// <summary>Gefunden, Version passt.</summary>
    Ready,

    /// <summary>Gefunden, aber älter als recommended; einige Funktionen fehlen.</summary>
    Outdated,

    /// <summary>Weder im gespeicherten Path noch im PATH oder in bekannten Ordnern.</summary>
    NotFound,

    /// <summary>Gespeicherter Path existiert nicht mehr und auch sonst nichts gefunden.</summary>
    InvalidPath,
}

/// <summary>State, gefundener Path und Version.</summary>
public sealed record IperfStatus(IperfState State, string? Path = null, IperfVersion? Version = null)
{
    /// <summary>iperf3 ist usable (auch wenn outdated).</summary>
    public AdvancedCapabilities Advanced { get; init; } = AdvancedCapabilities.All;

    public bool Usable => State is IperfState.Ready or IperfState.Outdated;
}
