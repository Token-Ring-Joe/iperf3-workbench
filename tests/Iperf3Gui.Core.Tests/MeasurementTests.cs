using Iperf3Gui.Core.Models;

namespace Iperf3Gui.Core.Tests;

public class MeasurementTests
{
    [Theory]
    [InlineData(1_000_000d, 1d)]
    [InlineData(941_500_000d, 941.5d)]
    [InlineData(0d, 0d)]
    public void MbitProSekunde_rechnet_mit_Dezimalpraefix(double bits, double erwartet) =>
        Assert.Equal(erwartet, new Measurement(1, bits).MbitPerSecond, precision: 6);
}
