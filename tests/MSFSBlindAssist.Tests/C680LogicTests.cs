using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

public class C680LogicTests
{
    [Fact]
    public void TakeoffSpeedsAtReferenceWeightAreTheTable()
        => Assert.Equal("V1 110, rotate 113, V2 121, flaps up 180 knots at 30775 pounds", C680Speeds.ComposeTakeoff(30775));

    [Fact]
    public void TakeoffSpeedsScaleWithWeightAndSaySo()
    {
        var s = C680Speeds.ComposeTakeoff(24000);
        Assert.Contains("estimated", s);
        Assert.Contains("V1 97", s); // 110 * sqrt(24000/30775) = 97.1
    }

    [Fact]
    public void UnknownWeightFallsBackToTheTable()
        => Assert.Contains("at reference weight", C680Speeds.ComposeTakeoff(null));

    [Fact]
    public void TakeoffSpeedsSetInTheAircraftAreSpoken()
        => Assert.Equal("V1 102, rotate 107, V2 116; flaps up 180 knots, estimated",
            C680Speeds.ComposeTakeoff(26061, 102, 107, 116));

    [Fact]
    public void TakeoffSpeedsNotSetSayItThenTheEstimate()
    {
        Assert.Equal("Takeoff speeds not set. Estimate: " + C680Speeds.ComposeTakeoff(26061),
            C680Speeds.ComposeTakeoff(26061, 0, 0, 0));
        Assert.StartsWith("Takeoff speeds not set.", C680Speeds.ComposeTakeoff(26061, 102, 107, 0));
        Assert.StartsWith("Takeoff speeds not set.", C680Speeds.ComposeTakeoff(26061, null, null, null));
    }

    [Fact]
    public void LandingSpeedsSetInTheAircraftAreSpoken()
        => Assert.Equal("Vref 99, Vapp 105 knots", C680Speeds.ComposeLanding(22503, 99, 105));

    [Fact]
    public void LandingSpeedsNotSetSayItThenTheEstimate()
        => Assert.Equal("Landing speeds not set. Estimate: " + C680Speeds.ComposeLanding(22503),
            C680Speeds.ComposeLanding(22503, 0, 105));

    [Fact]
    public void SpeedsReadTheSameOnACommaDecimalPc()
    {
        var before = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
            Assert.Equal("Vref 99, Vapp 105 knots", C680Speeds.ComposeLanding(22503.4, 99.4, 104.5));
            Assert.Contains("estimated at 22503 pounds", C680Speeds.ComposeLanding(22503.4, 0, 0));
        }
        finally { System.Globalization.CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public void StallSpeedsComeFromTheFlightModel()
    {
        Assert.Contains("clean 89", C680Speeds.ComposeStall(null));
        Assert.Contains("full flap 76", C680Speeds.ComposeStall(null));
        Assert.Contains("estimated", C680Speeds.ComposeStall(24000));
    }

    [Fact]
    public void BreakerLabelsAreUnique()
        => Assert.Equal(C680BreakerTable.Rows.Count, C680BreakerTable.Rows.Select(r => r.Label).Distinct(StringComparer.OrdinalIgnoreCase).Count());

    [Fact]
    public void SilentCachedReadoutsAreExcludedFromTheMonitorManager()
    {
        var vars = new SkywardC680Definition().GetVariables();
        foreach (var key in SkywardC680Definition.SilentCachedReadoutKeys)
            Assert.True(vars[key].ExcludeFromMonitorManager, key + " is cached-silent but would earn a Ctrl+M row");
    }
}
