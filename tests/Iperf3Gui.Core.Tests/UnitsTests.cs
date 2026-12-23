using System.Globalization;
using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Tests;

public class UnitsTests
{
    private static readonly CultureInfo De = CultureInfo.GetCultureInfo("de-DE");

    [Theory]
    [InlineData(846_000_000d, "846 Mbit/s")]
    [InlineData(1_250_000_000d, "1,25 Gbit/s")]
    [InlineData(19_400_000_000d, "19,4 Gbit/s")]
    [InlineData(9_960_000d, "9,96 Mbit/s")]
    [InlineData(512_000d, "512 kbit/s")]
    [InlineData(0d, "0,00 bit/s")]
    public void Rate_waehlt_passende_Einheit(double bits, string erwartet) =>
        Assert.Equal(erwartet, Units.Rate(bits, De));

    [Fact]
    public void Jitter_und_Verlust() 
    {
        Assert.Equal("1,05 ms", Units.Milliseconds(1.0502, De));
        Assert.Equal("0,3 %", Units.Percent(0.31, De));
        Assert.Equal("0 %", Units.Percent(0, De));
    }
}
