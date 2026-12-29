using System.Globalization;
using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The flare after the C680's KMIA 09 landing (2026-12-14; VG-27, VG-33, VG-34): the flare's own tone scale, the
/// level attitude at the speed now, the recovery sink and cue for a float or a balloon, and the spoken "Nose up",
/// "Nose down" and "Add power". Pure pieces; the manager's side is in <see cref="VisualGuidanceFlareManagerTests"/>.
/// </summary>
public class VisualGuidanceFlareRedesignTests
{
    // The one tone on the C680's 10° scale against the flare's 3°: a 2° error was 3.2 beeps a second and 60 Hz off
    // the centre (the tone's 200 to 800 Hz over ±10°); in the flare it is 6 beeps a second and 200 Hz.
    [Fact]
    public void The_flare_scale_makes_a_two_degree_error_three_times_louder()
    {
        double flare = VisualGuidanceOneTone.FlarePitchRangeDeg(10.0, VisualGuidanceVerticalTuning.Default.FlareTonePitchRangeDeg);
        Assert.Equal(3.0, flare);
        double before = new VisualGuidanceOneTone().Update(2.0, 0, 10.0, 12.0).PulseHz;
        double after = new VisualGuidanceOneTone().Update(2.0, 0, flare, 12.0).PulseHz;
        Assert.Equal(3.2, before, 0.01);
        Assert.Equal(6.0, after, 0.01);
        // The error the tone is given, stretched by the two ranges' ratio: 2° plays as 6.67° of the 10° scale, 200 Hz.
        Assert.Equal(200.0, 2.0 * 10.0 / flare * (800.0 - 200.0) / 2.0 / 10.0, 0.01);
        // 3° and beyond is the fastest beep.
        Assert.Equal(VisualGuidanceOneTone.FastestPulseHz, new VisualGuidanceOneTone().Update(3.0, 0, flare, 12.0).PulseHz, 0.01);
    }

    [Fact]
    public void The_flare_scale_is_never_wider_than_the_profiles_nor_inside_the_steady_window()
    {
        Assert.Equal(2.0, VisualGuidanceOneTone.FlarePitchRangeDeg(2.0, 3.0));
        Assert.Equal(1.5, VisualGuidanceOneTone.FlarePitchRangeDeg(10.0, 0.2));
        Assert.Equal(10.0, VisualGuidanceOneTone.FlarePitchRangeDeg(10.0, double.NaN));
        Assert.Equal(10.0, VisualGuidanceOneTone.FlarePitchRangeDeg(10.0, 0));
    }

    // The C680 (zero-lift attitude −3.35°): level at 2.79° at 112.8 kt is 6.5° at 89.5 kt, as its recording shows
    // (KMIA 09: 3.3° of pitch at 89 kt sank 750 fpm). Not measured: the learned attitude.
    [Fact]
    public void The_level_attitude_rises_as_the_aircraft_slows()
    {
        Assert.Equal(6.40, VisualGuidanceFlare.LevelAttitudeAtSpeed(2.79, 112.8, 89.5, -3.35), 0.05);
        Assert.Equal(2.79, VisualGuidanceFlare.LevelAttitudeAtSpeed(2.79, 112.8, 112.8, -3.35), 1e-9);
        Assert.Equal(2.79, VisualGuidanceFlare.LevelAttitudeAtSpeed(2.79, 112.8, 89.5, null), 1e-9);
        Assert.Equal(2.79, VisualGuidanceFlare.LevelAttitudeAtSpeed(2.79, double.NaN, 89.5, -3.35), 1e-9);
        Assert.Equal(2.79, VisualGuidanceFlare.LevelAttitudeAtSpeed(2.79, 112.8, 0, -3.35), 1e-9);
        // Faster than learned it comes down, within limits.
        Assert.True(VisualGuidanceFlare.LevelAttitudeAtSpeed(2.79, 100, 110, -3.35) < 2.79);
    }

    [Fact]
    public void The_recovery_sink_rises_with_the_height_to_its_cap()
    {
        Assert.Equal(150, VisualGuidanceFlare.RecoverySinkFpm(0, 150, 10, 450), 1e-9);
        Assert.Equal(210, VisualGuidanceFlare.RecoverySinkFpm(10, 150, 10, 450), 1e-9);
        Assert.Equal(390, VisualGuidanceFlare.RecoverySinkFpm(40, 150, 10, 450), 1e-9);
        Assert.Equal(450, VisualGuidanceFlare.RecoverySinkFpm(80, 150, 10, 450), 1e-9);
        Assert.Equal(150, VisualGuidanceFlare.RecoverySinkFpm(double.NaN, 150, 10, 450), 1e-9);
        Assert.Equal(150, VisualGuidanceFlare.RecoverySinkFpm(-5, 150, 10, 450), 1e-9);
    }

    // Climbing 400 fpm where 450 down is wanted: the whole way down to the recovery attitude. Sinking at the recovery
    // sink or faster: the cue untouched. Never up.
    [Fact]
    public void A_balloon_brings_the_cue_down_to_the_recovery_attitude_and_never_up()
    {
        Assert.Equal(1.4, VisualGuidanceFlare.BalloonCueDeg(3.3, 1.4, -400, 450, 200), 1e-9);
        Assert.Equal(3.3, VisualGuidanceFlare.BalloonCueDeg(3.3, 1.4, 450, 450, 200), 1e-9);
        Assert.Equal(3.3, VisualGuidanceFlare.BalloonCueDeg(3.3, 1.4, 700, 450, 200), 1e-9);
        Assert.Equal(2.35, VisualGuidanceFlare.BalloonCueDeg(3.3, 1.4, 350, 450, 200), 1e-9);   // half the band
        Assert.Equal(3.3, VisualGuidanceFlare.BalloonCueDeg(3.3, 5.0, -400, 450, 200), 1e-9);   // never up
        Assert.Equal(3.3, VisualGuidanceFlare.BalloonCueDeg(3.3, 1.4, double.NaN, 450, 200), 1e-9);
    }

    // 1.5° off says the way at once; the same way again only 2.5 s on; the other way at once; back inside 0.75° arms it.
    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    public void The_nose_call_is_said_at_once_and_repeated_on_real_time(int hz)
    {
        var gate = new VisualGuidanceNoseCallGate();
        double dt = 1.0 / hz;
        Assert.Equal(VisualGuidanceNoseCall.None, gate.Next(1.4, dt, 1.5, 2.5));
        Assert.Equal(VisualGuidanceNoseCall.Up, gate.Next(1.6, dt, 1.5, 2.5));
        int repeats = 0;
        for (int i = 0; i < 6 * hz; i++)
            if (gate.Next(2.0, dt, 1.5, 2.5) == VisualGuidanceNoseCall.Up) repeats++;
        Assert.Equal(2, repeats);                                                     // at 2.5 and 5.0 s
        Assert.Equal(VisualGuidanceNoseCall.Down, gate.Next(-3.5, dt, 1.5, 2.5));     // the other way, at once
        Assert.Equal(VisualGuidanceNoseCall.None, gate.Next(-3.5, dt, 1.5, 2.5));
        Assert.Equal(VisualGuidanceNoseCall.None, gate.Next(-0.5, dt, 1.5, 2.5));     // back on the cue: armed again
        Assert.Equal(VisualGuidanceNoseCall.Down, gate.Next(-1.5, dt, 1.5, 2.5));
        Assert.Equal(VisualGuidanceNoseCall.None, gate.Next(double.NaN, dt, 1.5, 2.5));
    }

    // "Sinking" is a nose-up call: it holds "Nose up" back for the repeat time.
    [Fact]
    public void A_line_that_says_the_same_holds_the_nose_call_back()
    {
        var gate = new VisualGuidanceNoseCallGate();
        gate.Said(VisualGuidanceNoseCall.Up);
        Assert.Equal(VisualGuidanceNoseCall.None, gate.Next(4.0, 0.5, 1.5, 2.5));
        Assert.Equal(VisualGuidanceNoseCall.Down, gate.Next(-4.0, 0.5, 1.5, 2.5));
    }

    // KMIA 09: 112.8 kt at the flare's start; 10 kt gone with the wheels still above 15 ft is "Add power".
    [Fact]
    public void Add_power_when_the_speed_is_spent_above_the_runway()
    {
        Assert.False(VisualGuidanceAddPower.Due(112.8, 104.0, 60, 10, 15));
        Assert.True(VisualGuidanceAddPower.Due(112.8, 102.8, 60, 10, 15));
        Assert.False(VisualGuidanceAddPower.Due(112.8, 95.0, 12, 10, 15));    // low: the speed is meant to go
        Assert.False(VisualGuidanceAddPower.Due(double.NaN, 95.0, 60, 10, 15));
    }

    // The words are constants, the same under a comma-decimal culture.
    [Theory]
    [InlineData("sv-SE")]
    [InlineData("de-DE")]
    public void The_flare_words_do_not_depend_on_the_culture(string culture)
    {
        var saved = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo(culture);
            var f = new VisualGuidanceStatus(VisualGuidanceReadoutPhase.Flare, 0, 0, 0, -400, 40, FlareAdvice: VisualGuidanceFlareAdvice.NoseDown);
            Assert.Equal("Flare, 40 feet. On the centreline. Target 400 down. Nose down.", VisualGuidanceStatusText.Compose(f));
        }
        finally { CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = saved; }
    }
}
