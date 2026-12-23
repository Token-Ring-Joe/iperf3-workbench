namespace Iperf3Gui.Core.Models;

/// <summary>A named, reusable set of client options.</summary>
public sealed record TestProfile(string Name, TestConfig Configuration);
