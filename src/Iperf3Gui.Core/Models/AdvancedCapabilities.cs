using System.Text.RegularExpressions;

namespace Iperf3Gui.Core.Models;

/// <summary>Options advertised by the particular executable, including community builds.</summary>
public sealed record AdvancedCapabilities(bool Dscp, bool Mss, bool Window, bool Omit, bool Bind)
{
    public static AdvancedCapabilities None { get; } = new(false, false, false, false, false);
    public static AdvancedCapabilities All { get; } = new(true, true, true, true, true);

    public static AdvancedCapabilities FromHelp(string help)
    {
        bool Has(string option) => Regex.IsMatch(help, @"(?<![\w-])" + Regex.Escape(option) + @"(?![\w-])");
        return new(Has("--dscp"), Has("--set-mss"), Has("--window"), Has("--omit"), Has("--bind"));
    }
}
