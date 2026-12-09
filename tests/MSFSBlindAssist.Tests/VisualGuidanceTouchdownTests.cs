using System.Globalization;
using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680's landing at ENGM 01L (2026-12-09). The flare's wheel height is the sim's own ground under the
/// aircraft (VG-32, <see cref="VisualGuidanceFlare.WheelHeightFt"/>): MSFS 2020's runway there lies 14.4 ft under
/// the navdata's 671 ft, which started the flare 15 ft high. And visual guidance switches itself off only once
/// the wheels have stayed down (VG-11, <see cref="VisualGuidanceTouchdown"/>): the first touch of a bounce,
/// 1.66 s on the runway before 6 s airborne again, switched it off for the whole bounce. The manager's runs fly
/// <see cref="VisualGuidanceTestRig"/> (runway 09, elevation 500 ft, 140 kt, the A320 default profile: flare
/// bias 12 ft, path bias 60 ft).
/// </summary>
public class VisualGuidanceTouchdownTests
{
    private const double Bias = 12.0, PathBiasFt = 60.0, Settle = 3.0;
    private const string Off = "Visual guidance off";

    // ---- The wheel height (pure) ----

    // ENGM 01L: the datum 94.4 ft above the sim's ground, which lies 14.4 ft under the threshold's 500 ft.
    [Fact]
    public void The_wheel_height_is_above_the_sims_own_ground()
        => Assert.Equal(94.4 - 4.5, VisualGuidanceFlare.WheelHeightFt(580, 94.4, 500, 4.5, 50), 9);

    // Over the sea before a cliff-top runway the ground under the aircraft is 200 ft under the threshold: not
    // the runway's, so the height above the threshold stands in.
    [Fact]
    public void Ground_far_from_the_runways_elevation_is_not_the_runway()
        => Assert.Equal(100 - 4.5, VisualGuidanceFlare.WheelHeightFt(600, 300, 500, 4.5, 50), 9);

    [Theory]
    [InlineData(50.0, 60.0 - 12)]    // the ground 50 ft under the threshold: still the runway's
    [InlineData(50.1, 10.0 - 12)]    // past the trust: the threshold's
    public void The_trust_reaches_exactly_its_distance(double groundBelowFt, double expected)
        => Assert.Equal(expected, VisualGuidanceFlare.WheelHeightFt(510, 10 + groundBelowFt, 500, 12, 50), 9);

    [Fact]
    public void No_ground_reading_falls_back_on_the_threshold()
        => Assert.Equal(80 - 12, VisualGuidanceFlare.WheelHeightFt(580, double.NaN, 500, 12, 50), 9);

    // ---- Landed for good (pure) ----

    private static bool Fly(VisualGuidanceTouchdown td, bool onGround, double seconds, int hz = 30)
    {
        bool settled = false;
        for (int i = 0; i < (int)Math.Round(seconds * hz); i++) settled = td.Update(onGround, 1.0 / hz);
        return settled;
    }

    [Fact]
    public void Settles_after_three_seconds_on_the_ground_after_a_flight()
    {
        var td = new VisualGuidanceTouchdown(Settle);
        Assert.False(Fly(td, false, 2));
        Assert.False(td.Update(true, 1.0 / 30));         // the first ground frame starts the count
        Assert.False(Fly(td, true, 2.9));
        Assert.True(Fly(td, true, 0.1));
        Assert.Equal(Settle, td.GroundSeconds, 6);
    }

    // The C680's bounce: 1.7 s on the runway, airborne again, then down for good: the count starts again.
    [Fact]
    public void A_bounce_starts_the_count_again()
    {
        var td = new VisualGuidanceTouchdown(Settle);
        Fly(td, false, 1);
        Assert.False(Fly(td, true, 1.7));
        Assert.False(Fly(td, false, 2));
        Assert.Equal(0, td.GroundSeconds);
        Assert.False(Fly(td, true, 2.9));
        Assert.True(Fly(td, true, 0.2));
    }

    // Pressed on the ramp (a preflight test): never airborne since, so it never switches itself off.
    [Fact]
    public void Pressed_on_the_ground_it_does_not_switch_itself_off()
    {
        var td = new VisualGuidanceTouchdown(Settle);
        Assert.False(Fly(td, true, 60));
    }

    // The same seconds at every update rate (VG-20).
    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    public void The_count_is_in_seconds_at_every_update_rate(int hz)
    {
        var td = new VisualGuidanceTouchdown(Settle);
        Fly(td, false, 1, hz);
        Assert.False(Fly(td, true, 3.0, hz));            // 3 s of frames, the first starting the count
        Assert.True(Fly(td, true, 1.0 / hz, hz));
    }

    // ---- Through the manager ----

    private static VisualGuidanceTestRig OnFinal(double groundBelowFt = 0)
    {
        var rig = new VisualGuidanceTestRig(groundBelowThresholdFt: groundBelowFt);
        rig.Place(6.0, 0, 0);
        rig.UpdateAt(0);
        rig.FlyFor(10, 30, _ => rig.Place(6.0, 0, 0));
        Assert.Equal("Final", rig.Phase);
        return rig;
    }

    // Over the threshold with the wheels wheelFt above the sim's own ground, which lies groundBelowFt under the
    // threshold's navdata elevation.
    private static void AtWheel(VisualGuidanceTestRig rig, double wheelFt, double groundBelowFt, double vsFpm = -742)
        => rig.Place(0.0, 0, 0, vsFpm: vsFpm, altOffsetFt: wheelFt + Bias - groundBelowFt - PathBiasFt);

    private static void Step(VisualGuidanceTestRig rig, double wheelFt, double groundBelowFt, double vsFpm = -742)
        => rig.FlyFor(1.0 / 30, 30, _ => AtWheel(rig, wheelFt, groundBelowFt, vsFpm));

    // At 742 fpm the flare starts 4.3 s out, at 53 ft of wheels, whether the sim's runway sits on the navdata's
    // elevation or 14.4 ft under it. Before VG-32 the 14.4 ft runway flared at 67 ft of real wheel height.
    [Theory]
    [InlineData(0.0)]
    [InlineData(14.4)]
    public void The_flare_starts_at_the_real_wheel_height(double groundBelowFt)
    {
        var rig = OnFinal(groundBelowFt);
        Step(rig, 60, groundBelowFt);
        Assert.Equal("Final", rig.Phase);
        Step(rig, 54, groundBelowFt);
        Assert.Equal("Final", rig.Phase);
        Step(rig, 53, groundBelowFt);
        Assert.Equal("Flare", rig.Phase);
    }

    // F in the flare says the real wheel height, culture-invariant: 20 ft above the sim's ground that lies 14.4 ft
    // under the threshold, which read 6 ft before.
    [Fact]
    public void F_in_the_flare_says_the_real_wheel_height()
        => UnderCulture("sv-SE", () =>
        {
            var rig = OnFinal(14.4);
            Step(rig, 53, 14.4);
            Step(rig, 20, 14.4);
            Assert.Equal("Flare, 20 feet. On the centreline. Target 350 down.", rig.Readout);
        });

    private static VisualGuidanceTestRig InTheFlare()
    {
        var rig = OnFinal();
        Step(rig, 53, 0);
        rig.FlyFor(1, 30, _ => AtWheel(rig, 5, 0, -300));
        Assert.Equal("Flare", rig.Phase);
        return rig;
    }

    private static void OnTheRunway(VisualGuidanceTestRig rig, double seconds)
    {
        rig.OnGround(true);
        rig.FlyFor(seconds, 30, _ => AtWheel(rig, 0, 0, 0));
    }

    // The C680 at ENGM: 1.7 s on the runway, then airborne again. Guidance stays on, back in the flare, and says
    // nothing of switching off; down for good, it switches off 3 s later, saying so once.
    [Fact]
    public void A_bounce_stays_in_the_flare_until_the_wheels_stay_down()
    {
        var rig = InTheFlare();
        OnTheRunway(rig, 1.7);
        Assert.Equal("Touchdown", rig.Phase);
        Assert.True(rig.IsActive);

        rig.OnGround(false);
        rig.FlyFor(2, 30, _ => AtWheel(rig, 15, 0, +300));
        Assert.True(rig.IsActive);
        Assert.Equal("Flare", rig.Phase);
        Assert.True(rig.Pitch > 2, $"the bounce's cue is {rig.Pitch:0.00}°");
        Assert.DoesNotContain(Off, rig.Speech.All);

        OnTheRunway(rig, 2.9);
        Assert.True(rig.IsActive);
        OnTheRunway(rig, 0.2);
        Assert.False(rig.IsActive);
        Assert.Single(rig.Speech.All, s => s == Off);
    }

    // A landing at any speed ends it: the count looks at nothing but the wheels (VG-11).
    [Theory]
    [InlineData(140.0)]
    [InlineData(20.0)]
    public void Down_for_good_it_switches_off_at_any_speed(double gsKt)
    {
        var rig = InTheFlare();
        rig.OnGround(true);
        rig.FlyFor(3.1, 30, _ => rig.Place(0.0, 0, 0, vsFpm: 0, altOffsetFt: Bias - PathBiasFt, gsKt: gsKt));
        Assert.False(rig.IsActive);
    }

    private static void UnderCulture(string name, Action action)
    {
        var saved = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(name);
        try { action(); }
        finally { CultureInfo.CurrentCulture = saved; }
    }
}
