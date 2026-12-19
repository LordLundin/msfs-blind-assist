using System.Globalization;
using VirtualPilot.Approach;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The flare trainer's pure logic (tools/VirtualPilot/Approach/FlareTrainerLogic.cs, compiled in by link): the key
/// ramp, the following measure over the last 50 ft and the spoken verdict, which speaks numbers the same on every PC.
/// </summary>
public class FlareTrainerLogicTests
{
    private const double Eps = 1e-9;

    // ---- KeyRamp ----

    [Fact]
    public void A_press_moves_the_tap_step_once_and_auto_repeat_moves_nothing()
    {
        var r = new KeyRamp(0.25, 3.0);
        Assert.Equal(0.25, r.Press(), 9);
        Assert.Equal(0.0, r.Press(), 9);   // the key's auto-repeat
        Assert.True(r.Held);
    }

    [Fact]
    public void Nothing_moves_before_the_hold_delay()
    {
        var r = new KeyRamp(0.25, 3.0, holdDelayS: 0.3);
        r.Press();
        Assert.Equal(0.0, r.Advance(0.29), 9);
    }

    [Fact]
    public void A_held_key_ramps_from_a_third_of_the_rate_to_the_full_rate()
    {
        var r = new KeyRamp(0.25, 3.0, holdDelayS: 0.3, rampS: 1.0);
        Assert.Equal(1.0, r.RateAt(0.3), 9);
        Assert.Equal(2.0, r.RateAt(0.8), 9);
        Assert.Equal(3.0, r.RateAt(1.3), 9);
        Assert.Equal(3.0, r.RateAt(5.0), 9);
        r.Press();
        // 0.3 s delay, 1 s ramp (1 + 2/2 = 2°), then 1 s at 3°/s.
        double moved = 0;
        for (int i = 0; i < 230; i++) moved += r.Advance(0.01);
        Assert.Equal(5.0, moved, 6);
    }

    [Fact]
    public void A_frame_straddling_the_hold_delay_moves_only_its_share()
    {
        var r = new KeyRamp(0.25, 3.0, holdDelayS: 0.3, rampS: 1.0);
        r.Press();
        // 0.1 s past the delay at 1°/s rising: 0.1 + 2 × 0.01 / 2 = 0.11.
        Assert.Equal(0.11, r.Advance(0.4), 9);
    }

    [Fact]
    public void Release_stops_the_movement_and_the_next_press_is_a_tap_again()
    {
        var r = new KeyRamp(0.25, 3.0);
        r.Press();
        r.Advance(1.0);
        r.Release();
        Assert.False(r.Held);
        Assert.Equal(0.0, r.Advance(1.0), 9);
        Assert.Equal(0.25, r.Press(), 9);
    }

    // ---- FlareFollowStats ----

    [Fact]
    public void Only_frames_at_or_below_50_ft_with_the_pilot_on_the_controls_count()
    {
        var s = new FlareFollowStats();
        s.Add(60, 5, 1);                              // above the window
        s.Add(50, 3, 2);                              // +1
        s.Add(30, 1, 3);                              // −2
        s.Add(20, 9, 0, pilotHasControls: false);     // a balloon's pull
        Assert.Equal(2, s.Frames);
        Assert.Equal(1.5, s.AverageDeg, 9);
        Assert.Equal(2.0, s.WorstDeg, 9);
        Assert.Equal(-0.5, s.MeanSignedDeg, 9);
    }

    [Fact]
    public void No_frames_reads_zero()
    {
        var s = new FlareFollowStats();
        Assert.Equal(0, s.Frames);
        Assert.Equal(0.0, s.AverageDeg);
        Assert.Equal(0.0, s.MeanSignedDeg);
    }

    [Fact]
    public void The_hand_back_grace_is_a_reaction_plus_the_time_to_close_the_gap()
    {
        Assert.Equal(FlareFollowStats.HandBackReactionS + 2.0, FlareFollowStats.HandBackGraceS(-6.0, 3.0), 9);
        Assert.Equal(FlareFollowStats.HandBackReactionS, FlareFollowStats.HandBackGraceS(0.0, 3.0), 9);
    }

    // ---- FlareVerdict ----

    private static FlareTry Try(double fpm, double avg, double worst, double ear = 200, double earWorst = 1.0, double signed = 0)
        => new(fpm, 1474, TouchdownPlace.Runway, avg, worst, signed, 100, ear, earWorst, 1.5);

    [Theory]
    [InlineData(200, 0.5, 1.0, 200, FlareVerdictKind.GoodFollowed)]
    [InlineData(200, 1.0, 3.0, 200, FlareVerdictKind.GoodOffCue)]
    [InlineData(600, 0.5, 1.0, 500, FlareVerdictKind.GuidanceHard)]
    [InlineData(600, 0.5, 1.0, 200, FlareVerdictKind.EarlierHard)]
    [InlineData(600, 1.0, 3.0, 200, FlareVerdictKind.FollowingHard)]
    [InlineData(600, 1.0, 3.0, 500, FlareVerdictKind.BothHard)]
    public void The_verdict_weighs_the_landing_the_following_and_the_ear_pilot(double fpm, double avg, double worst, double ear, FlareVerdictKind kind)
        => Assert.Equal(kind, FlareVerdict.Kind(Try(fpm, avg, worst, ear)));

    [Fact]
    public void Firm_is_the_boundary_a_landing_at_it_is_good()
    {
        Assert.Equal(FlareVerdictKind.GoodFollowed, FlareVerdict.Kind(Try(FlareVerdict.FirmFpm, 0.2, 0.5)));
        Assert.Equal(FlareVerdictKind.EarlierHard, FlareVerdict.Kind(Try(FlareVerdict.FirmFpm + 1, 0.2, 0.5)));
    }

    [Fact]
    public void The_worst_allowed_is_the_ear_pilots_own_when_larger_than_the_nose_call()
    {
        Assert.True(FlareVerdict.Followed(Try(200, 0.5, 2.5, earWorst: 3.0)));
        Assert.False(FlareVerdict.Followed(Try(200, 0.5, 2.5, earWorst: 1.0)));
        Assert.False(FlareVerdict.Followed(Try(200, 0.8, 1.0)));   // over half the nose call on average
    }

    [Fact]
    public void Nothing_measured_says_so_and_no_verdict()
    {
        var t = new FlareTry(300, 1474, TouchdownPlace.Runway, 0, 0, 0, 0, 200, 1, 1.5);
        Assert.Equal(FlareVerdictKind.NoMeasure, FlareVerdict.Kind(t));
        Assert.Equal("Touchdown 300 feet per minute, 1,470 feet past the threshold. Nothing to measure below 50 feet.", FlareVerdict.Compose(t));
    }

    [Fact]
    public void Compose_speaks_two_or_three_sentences_in_a_pilots_words()
    {
        Assert.Equal(
            "Touchdown 1,010 feet per minute, 1,470 feet past the threshold. Last 50 feet, your nose was 2.2 degrees off the cue on average, 5.9 at most, mostly below it. The ear pilot lands this start at 200: it was the following.",
            FlareVerdict.Compose(Try(1012, 2.21, 5.94, signed: -1.0)));
        Assert.Equal(
            "Touchdown 170 feet per minute, 1,470 feet past the threshold. Last 50 feet, your nose was 0.0 degrees off the cue on average, 0.1 at most. Good landing, on the cue.",
            FlareVerdict.Compose(Try(171, 0.01, 0.12)));
    }

    [Theory]
    [InlineData(TouchdownPlace.BeforeThreshold, -230, "230 feet before the threshold")]
    [InlineData(TouchdownPlace.PastRunwayEnd, 12160, "12,160 feet past the threshold, past the runway's end")]
    [InlineData(TouchdownPlace.BesideRunway, 900, "900 feet past the threshold, off the side of the runway")]
    public void Compose_says_where_the_wheels_came_down(TouchdownPlace place, double pastFt, string where)
    {
        var t = new FlareTry(200, pastFt, place, 0.1, 0.2, 0, 10, 200, 1, 1.5);
        Assert.StartsWith($"Touchdown 200 feet per minute, {where}.", FlareVerdict.Compose(t));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Spoken_and_logged_numbers_are_the_same_under_a_comma_decimal_culture(string culture)
    {
        var t = Try(1012, 2.21, 5.94, signed: -1.0);
        string spokenInv = FlareVerdict.Compose(t);
        string logInv = FlareVerdict.LogLine("KMIA", t, 52.4, 98.6, 31.2, true);
        var prev = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(spokenInv, FlareVerdict.Compose(t));
            Assert.Equal(logInv, FlareVerdict.LogLine("KMIA", t, 52.4, 98.6, 31.2, true));
            Assert.Contains("1,010 feet per minute", FlareVerdict.Compose(t));
            Assert.Contains("2.2 degrees", FlareVerdict.Compose(t));
            Assert.Contains("|avgOffCueDeg=2.21|", FlareVerdict.LogLine("KMIA", t, 52.4, 98.6, 31.2, true));
        }
        finally { CultureInfo.CurrentCulture = prev; }
    }

    [Fact]
    public void The_log_line_names_every_measure()
    {
        Assert.Equal(
            "TRY|KMIA|touchdownFpm=1012|pastThresholdFt=1474|place=Runway|avgOffCueDeg=2.21|worstOffCueDeg=5.94|meanSignedDeg=-1.00|frames=100|earPilotFpm=200|earPilotWorstDeg=1.00|flareStartWheelFt=52|touchdownKt=99|maxBalloonFt=31|powerAdded=True|verdict=FollowingHard",
            FlareVerdict.LogLine("KMIA", Try(1012, 2.21, 5.94, signed: -1.0), 52.4, 98.6, 31.2, true));
        Assert.Contains("|earPilotFpm=NA|", FlareVerdict.LogLine("X", Try(200, 0.1, 0.2, ear: double.NaN), double.NaN, 100, 0, false));
    }

    // ---- The game controller's stick and throttle ----

    [Theory]
    [InlineData(0, -1.0)]
    [InlineData(65535, 1.0)]
    [InlineData(32767, 0.0)]       // DirectInput's own middle of 0 to 65535, a hair under the exact centre
    [InlineData(-100, -1.0)]       // a reading past its range clamps
    public void A_raw_axis_reads_minus_one_to_one_over_its_range(int raw, double expected)
        => Assert.Equal(expected, StickMapping.Normalize(raw, 0, 65535), 3);

    [Fact]
    public void A_signed_range_reads_the_same_way_and_a_broken_range_reads_centre()
    {
        Assert.Equal(0.5, StickMapping.Normalize(500, -1000, 1000), 9);
        Assert.Equal(0.0, StickMapping.Normalize(500, 10, 10), 9);
    }

    [Fact]
    public void Inside_the_deadzone_the_stick_commands_nothing()
    {
        Assert.Equal(0.0, StickMapping.Deflection(0.0), 9);
        Assert.Equal(0.0, StickMapping.Deflection(StickMapping.DeadzoneFrac), 9);
        Assert.Equal(0.0, StickMapping.Deflection(-StickMapping.DeadzoneFrac), 9);
        Assert.Equal(0.0, StickMapping.Deflection(double.NaN), 9);
        Assert.True(StickMapping.DeadzoneFrac <= 0.05, "the centre deadzone stays small");
    }

    [Fact]
    public void Past_the_deadzone_the_deflection_rises_from_nothing_to_full_and_keeps_its_sign()
    {
        double dz = StickMapping.DeadzoneFrac;
        Assert.Equal(0.0, StickMapping.Deflection(dz + 1e-12), 6);          // no step leaving the deadzone
        Assert.Equal(0.5, StickMapping.Deflection(dz + (1 - dz) / 2), 9);
        Assert.Equal(1.0, StickMapping.Deflection(1.0), 9);
        Assert.Equal(-1.0, StickMapping.Deflection(-1.0), 9);
        Assert.Equal(-0.5, StickMapping.Deflection(-(dz + (1 - dz) / 2)), 9);
    }

    [Fact]
    public void Full_aft_stick_settles_on_the_full_pitch_rate_nose_up_and_full_forward_nose_down()
    {
        var r = new RateResponse(StickMapping.PitchRateFullDegS, StickMapping.PitchResponseS);
        for (int i = 0; i < 300; i++) r.Step(1.0, 1.0 / 30);
        Assert.Equal(5.0, r.Rate, 6);
        for (int i = 0; i < 300; i++) r.Step(-1.0, 1.0 / 30);
        Assert.Equal(-5.0, r.Rate, 6);
    }

    [Fact]
    public void The_gains_sit_the_recorded_pilot_rates_inside_the_stick_travel()
    {
        // The C680's recorded flare pitch rate (3°/s) and final roll rate (5°/s) need part of the travel, not all of it.
        Assert.Equal(5.0, StickMapping.PitchRateFullDegS, 9);
        Assert.Equal(10.0, StickMapping.RollRateFullDegS, 9);
        Assert.Equal(0.6, 3.0 / StickMapping.PitchRateFullDegS, 9);
    }

    [Fact]
    public void The_pitch_rate_follows_the_stick_with_the_short_period_lag()
    {
        var r = new RateResponse(5.0, 0.3);
        r.Step(1.0, 0.3);   // one time constant
        Assert.Equal(5.0 * (1 - Math.Exp(-1)), r.Rate, 9);
        // Frame size does not change where it gets: ten frames of 0.03 s land where one of 0.3 s does.
        var f = new RateResponse(5.0, 0.3);
        for (int i = 0; i < 10; i++) f.Step(1.0, 0.03);
        Assert.Equal(r.Rate, f.Rate, 9);
    }

    [Fact]
    public void Let_go_the_rate_dies_away_and_the_attitude_holds()
    {
        var r = new RateResponse(5.0, 0.3);
        for (int i = 0; i < 90; i++) r.Step(0.6, 1.0 / 30);
        Assert.Equal(3.0, r.Rate, 3);   // 60 % aft: the recorded pilot's 3°/s, settled in three seconds
        double moved = 0;
        for (int i = 0; i < 90; i++) moved += r.Step(0.0, 1.0 / 30) / 30;
        Assert.Equal(0.0, r.Rate, 3);
        Assert.InRange(moved, 0.7, 1.0);   // about rate × lag of overshoot, then still
        r.Reset();
        Assert.Equal(0.0, r.Rate, 9);
    }

    [Fact]
    public void A_stick_resting_near_centre_says_nothing_and_off_centre_says_where()
    {
        Assert.Null(StickMapping.OffCentreNote(0.05, -0.09));
        Assert.Equal("The stick rests 15 percent aft and 12 percent left of centre. Let go of it; if it stays there, calibrate it in Windows' game controller settings.",
            StickMapping.OffCentreNote(0.15, -0.12));
        Assert.StartsWith("The stick rests 30 percent forward of centre.", StickMapping.OffCentreNote(-0.3, 0.0));
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("sv-SE")]
    public void Spoken_stick_percentages_are_the_same_under_a_comma_decimal_culture(string culture)
    {
        string inv = StickMapping.OffCentreNote(0.155, 0.333)!;
        var prev = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo(culture);
            Assert.Equal(inv, StickMapping.OffCentreNote(0.155, 0.333));
            Assert.Contains("16 percent aft and 33 percent right", inv);
            Assert.Equal("8", StickMapping.Percent(-0.075));
        }
        finally { CultureInfo.CurrentCulture = prev; }
    }

    [Theory]
    [InlineData(-1.0, false, 1.0)]   // most throttles: the minimum is full forward
    [InlineData(1.0, false, 0.0)]
    [InlineData(-1.0, true, 0.0)]    // Shift T: the maximum is full forward
    [InlineData(0.0, true, 0.5)]
    public void The_throttle_reads_zero_back_to_one_forward(double normalized, bool reversed, double expected)
        => Assert.Equal(expected, ThrottleLever.ForwardFrac(normalized, reversed), 9);

    [Fact]
    public void A_throttle_left_where_it_rests_changes_no_power()
    {
        var lever = new ThrottleLever();
        lever.Rebase(0.0);   // resting at idle at the start of a try
        Assert.Equal(PowerCommand.None, lever.Update(0.0, atIdle: false));
        Assert.Equal(PowerCommand.None, lever.Update(0.05, atIdle: false));   // a tremor
        var unset = new ThrottleLever();
        Assert.Equal(PowerCommand.None, unset.Update(0.9, atIdle: true));     // its first reading is where it rests
    }

    [Fact]
    public void A_throttle_moved_sets_the_power_its_half_asks_for()
    {
        var lever = new ThrottleLever();
        lever.Rebase(0.8);
        // The flare's own idle with the lever still forward: it holds until the lever moves.
        Assert.Equal(PowerCommand.None, lever.Update(0.82, atIdle: true));
        Assert.Equal(PowerCommand.Approach, lever.Update(0.95, atIdle: true));   // pushed further: power back
        Assert.Equal(PowerCommand.Idle, lever.Update(0.2, atIdle: false));       // pulled back
        Assert.Equal(PowerCommand.None, lever.Update(0.0, atIdle: true));        // already idle
        Assert.Equal(PowerCommand.None, lever.Update(0.45, atIdle: true));       // still the back half
        Assert.Equal(PowerCommand.Approach, lever.Update(0.6, atIdle: true));
    }
}
