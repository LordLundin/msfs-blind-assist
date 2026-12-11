using System.Globalization;
using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The C680's landing at ENGM 01L (2026-12-09). The flare's wheel height is the sim's own ground under the
/// aircraft (VG-32, <see cref="VisualGuidanceFlare.WheelHeightFt"/>): MSFS 2020's runway there lies 14.4 ft under
/// the navdata's 671 ft, which started the flare 15 ft high. And at touchdown visual guidance hands the runway to
/// the rollout cue at once but stands by (VG-11, <see cref="VisualGuidanceTouchdown"/>): the bounce there, 1.66 s
/// on the runway before 6 s airborne again, had no guidance, as visual guidance had switched off at the first
/// touch. The manager's runs fly <see cref="VisualGuidanceTestRig"/> (runway 09, elevation 500 ft, 140 kt, the A320
/// default profile: flare bias 12 ft, path bias 60 ft).
/// </summary>
public class VisualGuidanceTouchdownTests
{
    private const double Bias = 12.0, PathBiasFt = 60.0, Standby = 5.0, BounceFt = 5.0, BandFt = 100.0;
    private const string Off = "Visual guidance off";
    private const string GoAroundOff = "Go around, visual guidance off";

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

    // ---- Touchdown, the stand-by and the bounce (pure) ----

    private static VisualGuidanceTouchdown New() => new(Standby, BounceFt, BandFt);

    // Each update of `seconds` at hz with the wheels as given: every event seen, in order, duplicates dropped.
    private static List<VisualGuidanceTouchdownEvent> Fly(VisualGuidanceTouchdown td, bool onGround, double wheelFt,
        double seconds, int hz = 30)
    {
        var seen = new List<VisualGuidanceTouchdownEvent>();
        for (int i = 0; i < (int)Math.Round(seconds * hz); i++)
        {
            var e = td.Update(onGround, wheelFt, 1.0 / hz);
            if (e != VisualGuidanceTouchdownEvent.None && (seen.Count == 0 || seen[^1] != e)) seen.Add(e);
        }
        return seen;
    }

    // The wheels touching after a flight hand over on that very frame: no wait.
    [Fact]
    public void The_touchdown_hands_over_on_its_own_frame()
    {
        var td = New();
        Fly(td, false, 40, 2);
        Assert.Equal(VisualGuidanceTouchdownEvent.Landed, td.Update(true, 0, 1.0 / 30));
        Assert.True(td.Landed);
    }

    // The C680 at ENGM: 1.7 s on the runway, 6 s airborne, then down for good: each touchdown hands over, the
    // bounce takes the tones back, and guidance ends after standing by 5 s on the runway.
    [Fact]
    public void A_bounce_goes_back_to_the_flare_and_the_next_touchdown_hands_over_again()
    {
        var td = New();
        Fly(td, false, 40, 2);
        Assert.Equal([VisualGuidanceTouchdownEvent.Landed], Fly(td, true, 0, 1.7));
        Assert.Equal([VisualGuidanceTouchdownEvent.Bounced], Fly(td, false, 12, 6));
        Assert.False(td.Landed);
        Assert.Equal([VisualGuidanceTouchdownEvent.Landed], Fly(td, true, 0, 4.9));
        Assert.Equal([VisualGuidanceTouchdownEvent.StandbyOver], Fly(td, true, 0, 0.2));
    }

    // A ground bit dropping out under the bounce height is still the runway: no flapping, and the stand-by
    // keeps counting through it. The landing assist's rollout cue ends for a bounce at the same 5 ft.
    [Fact]
    public void A_skip_under_the_bounce_height_is_still_the_runway()
    {
        var td = New();
        Fly(td, false, 40, 2);
        Fly(td, true, 0, 1);
        Assert.Empty(Fly(td, false, BounceFt, 0.5));
        Assert.True(td.Landed);
        Assert.Equal(1.5, td.GroundSeconds, 1);
        Assert.Equal([VisualGuidanceTouchdownEvent.Bounced], Fly(td, false, BounceFt + 0.1, 1.0 / 30));
    }

    // A touch-and-go or go-around climbing above the flare's band ends guidance (ROL-7 ends exit guidance).
    [Fact]
    public void Climbing_away_above_the_flare_band_ends_it()
    {
        var td = New();
        Fly(td, false, 40, 2);
        Fly(td, true, 0, 1);
        Assert.Equal([VisualGuidanceTouchdownEvent.Bounced], Fly(td, false, 60, 1));
        Assert.Equal([VisualGuidanceTouchdownEvent.ClimbedAway], Fly(td, false, BandFt + 1, 1.0 / 30));
    }

    // A touch-and-go: airborne off the runway at go-around power is a go-around on the frame the wheels pass the
    // bounce height, never a bounce back to the flare.
    [Fact]
    public void Airborne_at_go_around_power_after_a_touchdown_went_around()
    {
        var td = New();
        Fly(td, false, 40, 2);
        Fly(td, true, 0, 3);
        Assert.Equal(VisualGuidanceTouchdownEvent.None, td.Update(false, BounceFt, 1.0 / 30, goAroundPower: true));
        Assert.Equal(VisualGuidanceTouchdownEvent.WentAround, td.Update(false, BounceFt + 0.1, 1.0 / 30, goAroundPower: true));
        Assert.False(td.Landed);
    }

    // Bounced at idle, then the power pushed up in the air: a go-around from there.
    [Fact]
    public void Power_pushed_up_after_a_bounce_went_around()
    {
        var td = New();
        Fly(td, false, 40, 2);
        Fly(td, true, 0, 1);
        Assert.Equal([VisualGuidanceTouchdownEvent.Bounced], Fly(td, false, 20, 1));
        Assert.Equal(VisualGuidanceTouchdownEvent.WentAround, td.Update(false, 25, 1.0 / 30, goAroundPower: true));
    }

    // Go-around power before any touchdown is not this class's: the flare's own go-around rule has it.
    [Fact]
    public void Go_around_power_before_a_touchdown_is_nothing()
    {
        var td = New();
        for (int i = 0; i < 60; i++)
            Assert.Equal(VisualGuidanceTouchdownEvent.None, td.Update(false, 40, 1.0 / 30, goAroundPower: true));
    }

    // The highest lever that is a number counts, here at a threshold of 75 %; none read, or none a number, is no
    // go-around power.
    [Theory]
    [InlineData(100.0, 100.0, true)]
    [InlineData(75.0, 0.0, true)]        // exactly the threshold, on one lever
    [InlineData(0.0, 74.9, false)]
    [InlineData(0.0, 0.0, false)]        // idle in the flare
    [InlineData(-30.0, -30.0, false)]    // maximum reverse (the C680's stop)
    [InlineData(double.NaN, 100.0, true)]
    [InlineData(double.NaN, double.NaN, false)]
    [InlineData(double.PositiveInfinity, 0.0, false)]
    public void Go_around_power_is_the_highest_lever_at_the_threshold(double lever1, double lever2, bool expected)
        => Assert.Equal(expected, VisualGuidanceTouchdown.IsGoAroundPower([lever1, lever2], thresholdPercent: 75.0));

    // Before any touchdown a balloon above the band is no climb-away: the flare's own go-around rule has it.
    [Fact]
    public void Above_the_band_before_a_touchdown_is_not_a_climb_away()
        => Assert.Empty(Fly(New(), false, 300, 2));

    // Pressed on the ramp (a preflight test): never airborne since, so it neither hands over nor ends.
    [Fact]
    public void Pressed_on_the_ground_it_neither_stands_by_nor_ends()
    {
        var td = New();
        Assert.Empty(Fly(td, true, 0, 60));
        Assert.False(td.Landed);
    }

    // The same seconds at every update rate (VG-20).
    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    public void The_stand_by_is_in_seconds_at_every_update_rate(int hz)
    {
        var td = New();
        Fly(td, false, 40, 1, hz);
        Assert.DoesNotContain(VisualGuidanceTouchdownEvent.StandbyOver, Fly(td, true, 0, Standby, hz));   // the first frame starts the count
        Assert.Equal(VisualGuidanceTouchdownEvent.StandbyOver, td.Update(true, 0, 1.0 / hz));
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
        rig.FlyFor(1, 30, _ => AtWheel(rig, 6, 0, -300));
        Assert.Equal("Flare", rig.Phase);
        return rig;
    }

    private static void OnTheRunway(VisualGuidanceTestRig rig, double seconds)
    {
        rig.OnGround(true);
        rig.FlyFor(seconds, 30, _ => AtWheel(rig, 0, 0, 0));
    }

    // At touchdown: "Touchdown", the tones silent at once (the rollout cue has the runway), nothing waiting.
    // "Visual guidance off" only once the wheels have stayed down: said at the first contact, it was untrue
    // while a bounce still brought the tones back (C680, EDDF 25L, 2026-12-11).
    [Fact]
    public void The_touchdown_hands_the_runway_over_at_once()
    {
        var rig = InTheFlare();
        Assert.True(rig.SoundsTones);
        rig.OnGround(true);
        Step(rig, 0, 0, 0);
        Assert.Equal("Touchdown", rig.Phase);
        Assert.False(rig.SoundsTones);
        Assert.True(rig.IsActive);
        Assert.Equal("Touchdown", rig.Speech.All.Last());
        Assert.DoesNotContain(Off, rig.Speech.All);
    }

    // Down for the stand-by's whole time, it ends saying so, once.
    [Fact]
    public void Down_to_stay_it_says_visual_guidance_off_once()
    {
        var rig = InTheFlare();
        OnTheRunway(rig, Standby - 0.2);
        Assert.True(rig.IsActive);
        Assert.DoesNotContain(Off, rig.Speech.All);
        OnTheRunway(rig, 0.4);
        Assert.False(rig.IsActive);
        Assert.Single(rig.Speech.All, s => s == Off);
        Assert.Equal(Off, rig.Speech.All.Last());
    }

    // The C680 at ENGM: 1.7 s on the runway, then airborne again. Back in the flare with its tones and its cue,
    // nothing said; the next touchdown hands over again with "Touchdown"; 5 s down, it ends with "Visual guidance off".
    [Fact]
    public void A_bounce_goes_back_to_the_flare_until_the_wheels_stay_down()
    {
        var rig = InTheFlare();
        OnTheRunway(rig, 1.7);
        Assert.False(rig.SoundsTones);

        rig.OnGround(false);
        rig.FlyFor(2, 30, _ => AtWheel(rig, 15, 0, +300));
        Assert.True(rig.SoundsTones);
        Assert.Equal("Flare", rig.Phase);
        Assert.True(rig.Pitch > 2, $"the bounce's cue is {rig.Pitch:0.00}°");

        OnTheRunway(rig, 4.9);
        Assert.Equal("Touchdown", rig.Phase);
        Assert.False(rig.SoundsTones);
        Assert.True(rig.IsActive);
        Assert.DoesNotContain(Off, rig.Speech.All);
        OnTheRunway(rig, 0.2);
        Assert.False(rig.IsActive);
        Assert.Single(rig.Speech.All, s => s == Off);
        Assert.Equal(2, rig.Speech.All.Count(s => s == "Touchdown"));
        Assert.Single(rig.Speech.All, s => s.StartsWith("Visual guidance active", StringComparison.Ordinal));
    }

    // Lifts off and climbs at vsFpm from the runway to topWheelFt; afterEach sees every update.
    private static void ClimbOut(VisualGuidanceTestRig rig, double vsFpm, double topWheelFt, Action? afterEach = null)
    {
        rig.OnGround(false);
        double fromS = rig.Now;
        double seconds = topWheelFt / vsFpm * 60;
        rig.FlyFor(seconds, 30, t => AtWheel(rig, (t - fromS) * vsFpm / 60, 0, vsFpm), _ => afterEach?.Invoke());
    }

    // A touch-and-go at full power: guidance says "Go around, visual guidance off" once as the wheels leave the
    // runway and ends, the tones with it. The flare's tone never comes back to ask for its gentle descent, which
    // through the climb-out read as "nose down".
    [Fact]
    public void A_touch_and_go_at_full_power_goes_around_without_the_flare()
    {
        var rig = InTheFlare();
        rig.Throttle(0, 0);
        OnTheRunway(rig, 1.5);
        rig.Throttle(100, 100);
        OnTheRunway(rig, 2);
        Assert.True(rig.IsActive);
        Assert.DoesNotContain(GoAroundOff, rig.Speech.All);

        ClimbOut(rig, 1000, 300, () =>
        {
            Assert.False(rig.SoundsTones);
            Assert.NotEqual("Flare", rig.Phase);
        });
        Assert.False(rig.IsActive);
        Assert.Single(rig.Speech.All, s => s == GoAroundOff);
        Assert.Equal(GoAroundOff, rig.Speech.All.Last());
        Assert.DoesNotContain(Off, rig.Speech.All);   // the go-around's line says it
    }

    // A bounce at idle is still a bounce: back to the flare with its tones, nothing said.
    [Fact]
    public void An_idle_bounce_still_goes_back_to_the_flare()
    {
        var rig = InTheFlare();
        rig.Throttle(0, 0);
        OnTheRunway(rig, 1.7);
        int before = rig.Speech.All.Count();
        ClimbOut(rig, 300, 15);
        Assert.True(rig.IsActive);
        Assert.True(rig.SoundsTones);
        Assert.Equal("Flare", rig.Phase);
        Assert.Empty(rig.Speech.All.Skip(before));
    }

    // Climbing past the flare's 100 ft band without go-around power still ends guidance, now saying so.
    [Fact]
    public void A_climb_past_the_band_at_idle_ends_with_visual_guidance_off()
    {
        var rig = InTheFlare();
        rig.Throttle(0, 0);
        OnTheRunway(rig, 1.7);
        ClimbOut(rig, 1000, 150);
        Assert.False(rig.IsActive);
        Assert.Equal(Off, rig.Speech.All.Last());
        Assert.Single(rig.Speech.All, s => s == Off);   // the end's only
        Assert.DoesNotContain(GoAroundOff, rig.Speech.All);
    }

    // With no lever read (or none a number) a climb from the runway is a bounce, as before go-arounds were told apart.
    [Fact]
    public void Without_a_lever_reading_a_climb_is_a_bounce()
    {
        var rig = InTheFlare();
        rig.Throttle(double.NaN, double.NaN);
        OnTheRunway(rig, 1.7);
        ClimbOut(rig, 300, 15);
        Assert.True(rig.SoundsTones);
        Assert.Equal("Flare", rig.Phase);
    }

    // No bank callout on the runway while standing by: the tones are silent and the rollout cue steers.
    [Fact]
    public void No_bank_callout_while_standing_by()
    {
        var rig = InTheFlare();
        rig.OnGround(true);
        int before = rig.Speech.All.Count();
        rig.FlyFor(2, 30, _ => rig.Place(0.0, 0.02, 20, vsFpm: 0, altOffsetFt: Bias - PathBiasFt));
        Assert.DoesNotContain(rig.Speech.All.Skip(before), s => s.EndsWith(" left", StringComparison.Ordinal)
            || s.EndsWith(" right", StringComparison.Ordinal));
    }

    // A landing at any speed hands over and ends: nothing looks at the speed (VG-11).
    [Theory]
    [InlineData(140.0)]
    [InlineData(20.0)]
    public void Down_for_good_it_ends_at_any_speed(double gsKt)
    {
        var rig = InTheFlare();
        rig.OnGround(true);
        rig.FlyFor(Standby + 0.1, 30, _ => rig.Place(0.0, 0, 0, vsFpm: 0, altOffsetFt: Bias - PathBiasFt, gsKt: gsKt));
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
