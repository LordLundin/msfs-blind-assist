using MSFSBlindAssist.Aircraft;
using MSFSBlindAssist.Aircraft.DA40;
using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The flare that holds off (VG-37) and the aircraft's own vertical speed (VG-38), for the COWS DA40 (2026-12-30): its
/// cue follows the airspeed down to a slow, nose-up touchdown, and reads VELOCITY WORLD Y, its VERTICAL SPEED being 8.3 s
/// behind. Every other aircraft's flare is as it was.
/// </summary>
public class VisualGuidanceHoldOffTests
{
    private const double Bias = 2.7, PathBiasFt = 60.0, Gs = 73.0, Sink = -387.0;

    private static VisualGuidanceProfile Da40(DA40Variant variant = DA40Variant.XLS) => new CowsDA40Definition(variant).GetVisualGuidanceProfile();

    // A DA40 on final at 73 kt, level attitude 0.36°, then into its flare at 27 ft.
    private static VisualGuidanceTestRig Flaring(VisualGuidanceProfile profile, double airspeedKt = 73, double indicatedVs = Sink)
    {
        var rig = new VisualGuidanceTestRig(profile: profile);
        void Final(double _) { rig.Place(3.0, 0, 0, vsFpm: indicatedVs, gsKt: Gs, pitchDeg: -2.64); rig.Air(Sink, airspeedKt); }
        Final(0);
        rig.UpdateAt(0);
        rig.FlyFor(30, 30, Final);
        At(rig, 27, Sink, airspeedKt, indicatedVs);
        Assert.Equal("Flare", rig.Phase);
        return rig;
    }

    private static void At(VisualGuidanceTestRig rig, double wheelFt, double vsFpm, double airspeedKt, double? indicatedVs = null, double seconds = 0.1,
        double gsKt = Gs)
        => rig.FlyFor(seconds, 30, _ =>
        {
            rig.Place(0.0, 0, 0, vsFpm: indicatedVs ?? vsFpm, altOffsetFt: wheelFt + Bias - PathBiasFt, gsKt: gsKt, pitchDeg: 0.0);
            rig.Air(vsFpm, airspeedKt);
        });

    // At the wheels, settled at the touchdown sink: at 73 kt about the level attitude less that sink's angle, at 62 kt the
    // level attitude there plus half a degree, at 54 about 5.3°: COWS's "about 5 degrees at about 50".
    [Fact]
    public void The_cue_rises_as_the_airspeed_goes()
    {
        var rig = Flaring(Da40());
        At(rig, 0.5, -80, 73, seconds: 4);
        double at73 = rig.Pitch;
        At(rig, 0.5, -80, 62, seconds: 4);
        double at62 = rig.Pitch;
        At(rig, 0.5, -80, 54, seconds: 4);
        double at54 = rig.Pitch;
        Assert.InRange(at73, -0.6, 0.1);
        Assert.InRange(at62, 2.5, 3.3);
        Assert.InRange(at54, 4.8, 5.8);
    }

    // The power left on: the speed never goes, so the cue keeps asking for the touchdown sink, never level flight.
    [Fact]
    public void With_the_speed_held_the_cue_still_asks_for_a_descent()
    {
        var rig = Flaring(Da40());
        At(rig, 3, 0, 73, seconds: 5);
        double level = 0.36;
        Assert.True(rig.Pitch < level - 0.4, $"{rig.Pitch:F2}");
    }

    // Into a strong headwind the ground speed is under the 40 kt the law stops at; the airspeed is not.
    [Fact]
    public void A_headwind_does_not_drop_the_cue()
    {
        var rig = Flaring(Da40());
        At(rig, 0.5, -80, 54, seconds: 4, gsKt: 45);
        double before = rig.Pitch;
        At(rig, 0.5, -80, 54, seconds: 1, gsKt: 37);
        Assert.Equal(before, rig.Pitch, 0.3);
        // And under 40 kt of airspeed the cue stays up rather than falling back to the approach's attitude.
        At(rig, 0.5, -80, 38, seconds: 2, gsKt: 37);
        Assert.InRange(rig.Pitch, 5.0, 7.0);
    }

    // Without an airspeed (never read) the cue is the plain ramp, a number either way.
    [Fact]
    public void Without_an_airspeed_it_is_the_plain_ramp()
    {
        var rig = Flaring(Da40(), airspeedKt: double.NaN);
        At(rig, 0.5, -80, double.NaN, seconds: 4);
        Assert.InRange(rig.Pitch, 0.4, 1.4);
    }

    // The indicated vertical speed still reads the approach's sink low in the flare; the aircraft has all but stopped
    // descending. Reading the indicator, the cue asks for more nose-up on a sink that is gone.
    [Fact]
    public void The_da40_flares_on_its_own_vertical_speed_not_its_indicators()
    {
        var own = Flaring(Da40());
        At(own, 3, -80, 73, indicatedVs: -350, seconds: 3);
        var same = Flaring(Da40());
        At(same, 3, -80, 73, indicatedVs: -80, seconds: 3);
        Assert.Equal(same.Pitch, own.Pitch, 9);
        Assert.Equal(same.Readout, own.Readout);
    }

    // An aircraft that asks for neither reads neither, whatever they are.
    [Fact]
    public void Every_other_aircraft_is_blind_to_both()
    {
        double Fly(double velocity, double airspeed)
        {
            var rig = new VisualGuidanceTestRig();
            rig.Place(6.0, 0, 0); rig.Air(velocity, airspeed);
            rig.UpdateAt(0);
            rig.FlyFor(10, 30, _ => { rig.Place(6.0, 0, 0); rig.Air(velocity, airspeed); });
            foreach (double wheel in new[] { 53.0, 40, 25, 10, 2 })
                rig.FlyFor(1, 30, _ => { rig.Place(0.0, 0, 0, vsFpm: -400, altOffsetFt: wheel + 12.0 - PathBiasFt); rig.Air(velocity, airspeed); });
            Assert.Equal("Flare", rig.Phase);
            return rig.Pitch;
        }
        Assert.Equal(Fly(double.NaN, double.NaN), Fly(+500, 60), 12);
    }

    [Fact]
    public void A_profile_flares_the_old_way_by_default()
    {
        var p = new VisualGuidanceProfile();
        Assert.False(p.FlareHoldsOff);
        Assert.False(p.UsesTrueVerticalSpeed);
        Assert.Null(p.GuidedTouchdownSinkFpm);
    }

    [Theory]
    [InlineData(typeof(FenixA320Definition))]
    [InlineData(typeof(FlyByWireA320Definition))]
    [InlineData(typeof(HeadwindA330Definition))]
    [InlineData(typeof(FlyByWireA380Definition))]
    [InlineData(typeof(PMDG777Definition))]
    [InlineData(typeof(PMDG737Definition))]
    [InlineData(typeof(IFly737MAXDefinition))]
    [InlineData(typeof(TFDiMD11Definition))]
    [InlineData(typeof(HorizonSim787Definition))]
    [InlineData(typeof(IniBuildsA350Definition))]
    [InlineData(typeof(MSFSBlindAssist.Aircraft.Citation680.SkywardC680Definition))]
    public void Only_the_da40_holds_off(Type definition)
    {
        var aircraft = (IAircraftDefinition)Activator.CreateInstance(definition)!;
        try
        {
            var p = aircraft.GetVisualGuidanceProfile();
            Assert.False(p.FlareHoldsOff);
            Assert.False(p.UsesTrueVerticalSpeed);
            Assert.Null(p.GuidedTouchdownSinkFpm);
        }
        finally
        {
            (aircraft as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public void The_extra_attitude_comes_with_the_speed_lost()
    {
        Assert.Equal(-0.7, VisualGuidanceFlare.HoldOffAboveLevelDeg(0.5, 0.7, 73, 73, 0.1), 1e-9);
        Assert.Equal(-0.1, VisualGuidanceFlare.HoldOffAboveLevelDeg(0.5, 0.7, 73, 73 * 0.95, 0.1), 1e-9);
        Assert.Equal(0.5, VisualGuidanceFlare.HoldOffAboveLevelDeg(0.5, 0.7, 73, 60, 0.1), 1e-9);
        // Faster than the approach, or with no speed: the touchdown sink's attitude.
        Assert.Equal(-0.7, VisualGuidanceFlare.HoldOffAboveLevelDeg(0.5, 0.7, 73, 80, 0.1), 1e-9);
        Assert.Equal(-0.7, VisualGuidanceFlare.HoldOffAboveLevelDeg(0.5, 0.7, double.NaN, 60, 0.1), 1e-9);
        Assert.Equal(-0.7, VisualGuidanceFlare.HoldOffAboveLevelDeg(0.5, 0.7, 73, double.NaN, 0.1), 1e-9);
    }

    // The trim and the speed it was learned at are smoothed together, so slowing on final leaves them a pair.
    [Fact]
    public void The_trim_learner_keeps_the_speed_the_trim_was_learned_at()
    {
        var learner = new VisualGuidanceTrimLearner(6.0, VisualGuidanceVerticalTuning.Default);
        Assert.True(double.IsNaN(learner.TrimSpeedKt));
        learner.UpdatePathAngle(-387, 73, 0);
        for (int i = 0; i < 300; i++) learner.UpdateTrim(-2.64, 73, 1 / 30.0, 73);
        Assert.Equal(73, learner.TrimSpeedKt, 1e-9);
        for (int i = 0; i < 60; i++) learner.UpdateTrim(-2.64, 73, 1 / 30.0, 65);
        Assert.InRange(learner.TrimSpeedKt, 70.5, 72.5);
        learner.UpdateTrim(-2.64, 73, 1 / 30.0);
        Assert.InRange(learner.TrimSpeedKt, 70.5, 72.5);
    }
}
