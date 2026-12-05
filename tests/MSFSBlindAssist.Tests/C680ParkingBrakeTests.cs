using System.Globalization;
using MSFSBlindAssist.Aircraft.Citation680;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// PARK BRAKE Set on the C680 ([C680-23]): full braking with the handle in one string on both simulators, the
/// pedals let go after the hold, and the read-back decision and its words (SovereignMfdPlugins.js, package 1.0.7:
/// the brakes latch only with both toe pressures over 2000 psi, toe psi = pedal x p x p / 3000).
/// </summary>
public class C680ParkingBrakeTests
{
    private const string SetCode =
        "16383 (>K:AXIS_LEFT_BRAKE_SET) 16383 (>K:AXIS_RIGHT_BRAKE_SET) 1 (>L:SW_SOV_PARKING_BRAKE, Bool)";

    [Theory]
    [InlineData(C680Sim.Fs2020)]
    [InlineData(C680Sim.Fs2024)]
    public void SetIsFullBrakingWithTheHandleInOneUniqueString(C680Sim sim)
    {
        var c = C680Commands.For("C680_PARK_BRAKE", 1, sim).Single();
        Assert.Equal(SetCode, c.Code);
        Assert.True(c.Unique);
    }

    [Theory]
    [InlineData(C680Sim.Fs2020)]
    [InlineData(C680Sim.Fs2024)]
    public void ReleaseIsThePlainHandleWrite(C680Sim sim)
    {
        var c = C680Commands.For("C680_PARK_BRAKE", 0, sim).Single();
        Assert.Equal("0 (>L:SW_SOV_PARKING_BRAKE, Bool)", c.Code);
        Assert.True(c.Unique);
    }

    [Fact]
    public void SetNeverSendsTheBrakesKey()
        // The plugin ramps K:BRAKES like a held key and zeroes the input 350 ms after the last one.
        => Assert.DoesNotContain("(>K:BRAKES)", C680Commands.For("C680_PARK_BRAKE", 1, C680Sim.Fs2020).Single().Code);

    [Fact]
    public void PedalsReleaseLetsBothAxesGo()
    {
        Assert.Equal("-16383 (>K:AXIS_LEFT_BRAKE_SET) -16383 (>K:AXIS_RIGHT_BRAKE_SET)", C680Commands.ParkBrakePedalsRelease.Code);
        Assert.True(C680Commands.ParkBrakePedalsRelease.Unique);
    }

    [Fact]
    public void FullPedalLatchesFromTheMinimumPressure()
    {
        // toe psi at full pedal = p * (p / 3000); the plugin latches above 2000.
        double p = C680ParkingBrake.MinHoldPressurePsi;
        Assert.True(p * p / 3000 > 2000);
        Assert.True((p - 1) * (p - 1) / 3000 < 2000);
    }

    [Theory]
    [InlineData(1.0, 0.0, C680ParkBrakeOutcome.Held)]        // held, whatever the pressure reads
    [InlineData(1.0, null, C680ParkBrakeOutcome.Held)]
    [InlineData(0.0, 0.0, C680ParkBrakeOutcome.NoPressure)]  // engines off, AUX pump off
    [InlineData(0.0, 2000.0, C680ParkBrakeOutcome.NoPressure)]
    [InlineData(0.0, 2449.0, C680ParkBrakeOutcome.NoPressure)]
    [InlineData(0.0, 2700.0, C680ParkBrakeOutcome.NotHeld)]  // AUX pump pressure, yet not held
    [InlineData(0.0, 3000.0, C680ParkBrakeOutcome.NotHeld)]
    [InlineData(0.0, null, C680ParkBrakeOutcome.NotHeld)]    // pressure unread: no reason claimed
    [InlineData(null, 3000.0, C680ParkBrakeOutcome.Unread)]
    public void TheReadBackDecides(double? held, double? psi, C680ParkBrakeOutcome expected)
        => Assert.Equal(expected, C680ParkingBrake.Decide(held, psi));

    [Fact]
    public void HeldSaysOnlyThatItHolds()
        => Assert.Equal("Parking brake held", C680ParkingBrake.Message(C680ParkBrakeOutcome.Held, 3000));

    [Fact]
    public void NoPressureSaysWhyAndWhatToDo()
        => Assert.Equal("Parking brake not held: no hydraulic pressure. Start an engine or turn on the AUX hydraulic pump.",
                        C680ParkingBrake.Message(C680ParkBrakeOutcome.NoPressure, 0));

    [Fact]
    public void NotHeldWithPressureIsPlain()
        => Assert.Equal("Parking brake not held", C680ParkingBrake.Message(C680ParkBrakeOutcome.NotHeld, 3000));

    [Fact]
    public void UnreadSaysNothing()
        => Assert.Null(C680ParkingBrake.Message(C680ParkBrakeOutcome.Unread, null));

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void LowPressureIsSaidInvariantUnderACommaCulture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal("Parking brake not held: hydraulic pressure only 1234 psi. Start an engine or turn on the AUX hydraulic pump.",
                         C680ParkingBrake.Message(C680ParkBrakeOutcome.NoPressure, 1234.4));
        }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
