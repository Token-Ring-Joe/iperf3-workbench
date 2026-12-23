namespace Iperf3Gui.Core.Models;

/// <summary>Result of checking the installed iperf3 executable.</summary>
public enum IperfState
{
    /// <summary>A supported version was found.</summary>
    Ready,

    /// <summary>Found an older version with limited functionality.</summary>
    Outdated,

    /// <summary>No executable was found in the saved location, PATH or known directories.</summary>
    NotFound,

    /// <summary>The saved path is invalid and no alternative was found.</summary>
    InvalidPath,
}

/// <summary>Detection state, executable path and version.</summary>
public sealed record IperfStatus(IperfState State, string? Path = null, IperfVersion? Version = null)
{
    /// <summary>Options advertised by the detected executable.</summary>
    public AdvancedCapabilities Advanced { get; init; } = AdvancedCapabilities.All;

    public bool Usable => State is IperfState.Ready or IperfState.Outdated;
}
