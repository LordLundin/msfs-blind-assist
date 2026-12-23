using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The trim learner (<see cref="VisualGuidanceTrimLearner"/>): the aircraft's pitch minus its flight path,
/// smoothed over about 20 s, so a push or a pull barely moves it. A jet at 140 kt, updates at 30 Hz.
/// </summary>
public class VisualGuidanceTrimLearnerTests
{
    private const double Dt = 1.0 / 30, Gs = 140.0, FpmPerKt = 101.269;

    // The vertical speed of a flight path angle at 140 kt, as the learner reads it back (atan).
    private static double VsFor(double gammaDeg) => Math.Tan(gammaDeg * Math.PI / 180) * Gs * FpmPerKt;

    private static VisualGuidanceTrimLearner Settled(double pitch, double gammaDeg)
    {
        var learner = new VisualGuidanceTrimLearner(6.0, VisualGuidanceVerticalTuning.Default);
        for (int i = 0; i < 30 * 60; i++) learner.Update(pitch, VsFor(gammaDeg), Gs, Dt);
        return learner;
    }

    [Fact]
    public void First_sample_sets_the_trim()
    {
        var learner = new VisualGuidanceTrimLearner(6.0, VisualGuidanceVerticalTuning.Default);
        Assert.False(learner.HasData);
        Assert.Equal(6.0, learner.TrimDeg, 9);
        learner.Update(2.0, -742, 140, 0);
        Assert.True(learner.HasData);
        Assert.Equal(4.997, learner.TrimDeg, 0.01);
    }

    // That first sample comes on the first update after Ctrl+V, before the first tone is worked out, so the
    // value the learner starts from is never heard in flight. It is one fixed number inside visual guidance.
    // Until 2026-11-09 each aircraft could set it (the profile's TypicalApproachAoaDeg: 6° on the A320s, 4.5°
    // on the A330 and 777, 5° on the MD-11), a guess per aircraft for something the guidance measures. An
    // aircraft that still sets it drops the line; the setting does not come back.
    [Fact]
    public void No_aircraft_sets_the_attitude_the_learner_starts_from()
        => Assert.Null(typeof(MSFSBlindAssist.Aircraft.VisualGuidanceProfile).GetProperty("TypicalApproachAoaDeg"));

    // The pilot pushes 1° (pitch 2 to 1); the flight path follows over 2.5 s, as the harness's jet flies.
    [Fact]
    public void A_push_barely_moves_it()
    {
        var learner = Settled(2.0, -3.0);
        Assert.Equal(5.0, learner.TrimDeg, 0.001);
        double gamma = -3.0, worst = 0;
        for (int i = 0; i < 30 * 10; i++)
        {
            gamma += ((1.0 - 5.0) - gamma) / 2.5 * Dt;
            learner.Update(1.0, VsFor(gamma), Gs, Dt);
            worst = Math.Max(worst, Math.Abs(learner.TrimDeg - 5.0));
        }
        Assert.True(worst <= 0.35, $"the trim moved {worst:0.000}°");
    }

    [Fact]
    public void It_follows_a_new_trim_in_twenty_seconds()
    {
        var learner = Settled(2.0, -3.0);
        for (int i = 0; i < 30 * 20; i++) learner.Update(3.0, VsFor(-3.0), Gs, Dt);
        Assert.Equal(0.37, 6.0 - learner.TrimDeg, 0.03);
    }

    // The pilot's own swings on final: 2° either way every 9 s, the flight path following 2 s behind (the C680's
    // MYNN 14 final of 2026-12-14 swung 4.5° over about 9 s, and at a 6 s time constant the trim moved 1.3° with it).
    [Fact]
    public void A_pilot_swinging_two_degrees_moves_it_under_a_quarter_degree()
    {
        var learner = Settled(2.0, -3.0);
        double gamma = -3.0, low = double.MaxValue, high = double.MinValue;
        for (int i = 0; i < 30 * 60; i++)
        {
            double pitch = 2.0 + 2.0 * Math.Sin(2 * Math.PI * (i * Dt) / 9.0);
            gamma += ((pitch - 5.0) - gamma) / 2.0 * Dt;
            learner.Update(pitch, VsFor(gamma), Gs, Dt);
            if (i < 30 * 20) continue;   // past the first swings
            low = Math.Min(low, learner.TrimDeg);
            high = Math.Max(high, learner.TrimDeg);
        }
        Assert.True(high - 5.0 <= 0.25 && 5.0 - low <= 0.25, $"the trim swung {low:0.00}° to {high:0.00}°");
    }

    // Switched on in a pitch change, the first sample is off; it fades at the start-up 6 s (2° to 0.74° in 6 s),
    // not at the full 20 s (1.48° left).
    [Fact]
    public void A_first_sample_taken_in_a_pitch_change_fades_in_six_seconds()
    {
        var learner = new VisualGuidanceTrimLearner(6.0, VisualGuidanceVerticalTuning.Default);
        learner.Update(4.0, VsFor(-3.0), Gs, 0);          // 2° above the trim the aircraft flies
        Assert.Equal(7.0, learner.TrimDeg, 0.01);
        for (int i = 0; i < 30 * 6; i++) learner.Update(2.0, VsFor(-3.0), Gs, Dt);
        Assert.Equal(0.74, learner.TrimDeg - 5.0, 0.03);
    }

    // Past the warm-up it is the time constant's own smoothing: a change at 40 s moves it as slowly as at 60 s.
    [Fact]
    public void After_the_time_constant_the_warm_up_is_over()
    {
        var early = new VisualGuidanceTrimLearner(6.0, VisualGuidanceVerticalTuning.Default);
        for (int i = 0; i < 30 * 40; i++) early.Update(2.0, VsFor(-3.0), Gs, Dt);
        var late = Settled(2.0, -3.0);
        for (int i = 0; i < 30 * 5; i++)
        {
            early.Update(3.0, VsFor(-3.0), Gs, Dt);
            late.Update(3.0, VsFor(-3.0), Gs, Dt);
        }
        Assert.Equal(late.TrimDeg, early.TrimDeg, 9);
    }

    // In the flare (stage 6) the flight path keeps being read, for the time to touchdown, while the level
    // attitude learned before it is held.
    [Fact]
    public void The_flight_path_keeps_up_while_the_trim_is_held()
    {
        var learner = Settled(2.0, -3.0);
        double trim = learner.TrimDeg;
        for (int i = 0; i < 30 * 5; i++) learner.UpdatePathAngle(VsFor(-1.0), Gs, Dt);
        Assert.Equal(-1.0, learner.PathAngleDeg, 0.02);
        Assert.Equal(trim, learner.TrimDeg, 9);
        // The split halves learn exactly what Update learns.
        var whole = Settled(2.0, -3.0);
        var split = Settled(2.0, -3.0);
        for (int i = 0; i < 30 * 3; i++)
        {
            whole.Update(3.0, VsFor(-2.0), Gs, Dt);
            split.UpdatePathAngle(VsFor(-2.0), Gs, Dt);
            split.UpdateTrim(3.0, Gs, Dt);
        }
        Assert.Equal(whole.TrimDeg, split.TrimDeg, 12);
        Assert.Equal(whole.PathAngleDeg, split.PathAngleDeg, 12);
    }

    [Fact]
    public void Slow_or_wild_samples_are_skipped()
    {
        var learner = Settled(2.0, -3.0);
        double before = learner.TrimDeg;
        for (int i = 0; i < 30 * 5; i++) learner.Update(8.0, VsFor(-3.0), 30, Dt);
        Assert.Equal(before, learner.TrimDeg, 9);
        for (int i = 0; i < 30 * 5; i++) learner.Update(30.0, 0, Gs, Dt);
        Assert.Equal(before, learner.TrimDeg, 9);
    }
}
