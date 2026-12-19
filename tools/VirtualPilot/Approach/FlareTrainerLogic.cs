using System.Globalization;

namespace VirtualPilot.Approach;

// The flare trainer's pure logic (docs/virtual-pilot.md, "Flare trainer"): the key ramp, the following
// measure over the last 50 ft, the spoken verdict, and the game controller's stick and throttle mapping. No app or harness types, so the test project
// compiles this file in by link and pins it (FlareTrainerLogicTests).

/// <summary>
/// One direction of a key that moves an attitude: a press moves it <see cref="TapStepDeg"/> at once; held past
/// <see cref="HoldDelayS"/> it keeps moving, at <see cref="StartRateDegS"/> rising to <see cref="MaxRateDegS"/>
/// over <see cref="RampS"/>. Key auto-repeat is not a press: the caller counts a press only on the first key-down.
/// </summary>
sealed class KeyRamp
{
    public double TapStepDeg { get; }
    public double HoldDelayS { get; }
    public double StartRateDegS { get; }
    public double MaxRateDegS { get; }
    public double RampS { get; }

    private double _heldS;
    private bool _held;

    public KeyRamp(double tapStepDeg, double maxRateDegS, double holdDelayS = 0.3, double rampS = 1.0)
    {
        TapStepDeg = tapStepDeg;
        MaxRateDegS = maxRateDegS;
        StartRateDegS = maxRateDegS / 3.0;
        HoldDelayS = holdDelayS;
        RampS = rampS;
    }

    public bool Held => _held;

    /// <summary>The key goes down: the tap's step, and the hold starts counting.</summary>
    public double Press()
    {
        if (_held) return 0;   // already down: auto-repeat
        _held = true;
        _heldS = 0;
        return TapStepDeg;
    }

    /// <summary>The key comes up: the movement stops.</summary>
    public void Release() { _held = false; _heldS = 0; }

    /// <summary>How far the attitude moves in the next <paramref name="dt"/> seconds of holding (0 when not held).</summary>
    public double Advance(double dt)
    {
        if (!_held || dt <= 0) return 0;
        double from = _heldS, to = _heldS + dt;
        _heldS = to;
        // The movement past the hold delay, integrated so a frame straddling the delay moves only its share.
        return Integral(to) - Integral(from);
    }

    /// <summary>The rate after <paramref name="heldS"/> seconds held, degrees a second.</summary>
    public double RateAt(double heldS)
    {
        if (heldS < HoldDelayS) return 0;
        double k = RampS > 0 ? Math.Min(1.0, (heldS - HoldDelayS) / RampS) : 1.0;
        return StartRateDegS + (MaxRateDegS - StartRateDegS) * k;
    }

    // The degrees moved from the key going down to heldS seconds held (the tap's step left out).
    private double Integral(double heldS)
    {
        double s = heldS - HoldDelayS;
        if (s <= 0) return 0;
        double ramp = Math.Min(s, RampS);
        double moved = StartRateDegS * ramp + (RampS > 0 ? (MaxRateDegS - StartRateDegS) * ramp * ramp / (2 * RampS) : 0);
        if (s > RampS) moved += MaxRateDegS * (s - RampS);
        return moved;
    }
}

/// <summary>
/// How closely the pilot's pitch followed the cue (visual guidance's desired pitch) over the last
/// <see cref="WindowFt"/> of wheel height. Frames where the pilot did not have the controls (a balloon
/// scenario's pull) are left out.
/// </summary>
sealed class FlareFollowStats
{
    public const double WindowFt = 50.0;

    /// <summary>After the controls are handed back (a balloon's pull), the reaction a pilot is given before it counts, s.</summary>
    public const double HandBackReactionS = 1.0;

    /// <summary>
    /// How long after the hand-back the following is not measured: a reaction, then the time the nose needs at
    /// <paramref name="pitchRateDegS"/> to close the <paramref name="gapDeg"/> left between it and the cue. A pilot
    /// cannot be on the cue sooner, so those frames say nothing about the following.
    /// </summary>
    public static double HandBackGraceS(double gapDeg, double pitchRateDegS)
        => HandBackReactionS + (pitchRateDegS > 0 ? Math.Abs(gapDeg) / pitchRateDegS : 0);

    private double _sumAbs, _sumSigned, _worst;
    private int _n;

    /// <summary>One frame: the wheel height, the pitch flown and the cue's, degrees nose up.</summary>
    public void Add(double wheelFt, double pitchDeg, double cueDeg, bool pilotHasControls = true)
    {
        if (!pilotHasControls || wheelFt > WindowFt || double.IsNaN(cueDeg) || double.IsNaN(pitchDeg)) return;
        double e = pitchDeg - cueDeg;
        _sumAbs += Math.Abs(e);
        _sumSigned += e;
        _worst = Math.Max(_worst, Math.Abs(e));
        _n++;
    }

    public int Frames => _n;
    /// <summary>The mean size of the difference, degrees; 0 with no frames.</summary>
    public double AverageDeg => _n > 0 ? _sumAbs / _n : 0;
    /// <summary>The largest difference, degrees.</summary>
    public double WorstDeg => _worst;
    /// <summary>The mean signed difference, pitch less cue: + the nose above what was asked.</summary>
    public double MeanSignedDeg => _n > 0 ? _sumSigned / _n : 0;
}

/// <summary>Where the wheels came down.</summary>
public enum TouchdownPlace { Runway, BeforeThreshold, PastRunwayEnd, BesideRunway }

/// <summary>What one try measured, for the verdict and the log line.</summary>
sealed record FlareTry(
    double TouchdownFpm, double PastThresholdFt, TouchdownPlace Place,
    double AverageDeg, double WorstDeg, double MeanSignedDeg, int Frames,
    double EarPilotFpm, double EarPilotWorstDeg, double NoseCallDeg);

/// <summary>Whose landing it was (public: the tests' theories take it as a parameter).</summary>
public enum FlareVerdictKind { GoodFollowed, GoodOffCue, GuidanceHard, EarlierHard, FollowingHard, BothHard, NoMeasure }

/// <summary>
/// The spoken result of a try, two or three sentences in a pilot's words, numbers in the invariant culture
/// (CORE-21): the landing, how the nose followed the cue over the last 50 ft, and whose landing it was.
/// </summary>
static class FlareVerdict
{
    /// <summary>
    /// A firm landing: above this sink at the wheels the try is called hard. A judgement (6 ft/s), not a number
    /// from the app; the harness's ear pilot lands the C680 starts at about 140 to 290 fpm.
    /// </summary>
    public const double FirmFpm = 360.0;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>
    /// Followed: on average within half the nose-call threshold, and never further off than the nose call or the
    /// ear pilot's own worst, whichever is larger: visual guidance would have said "Nose up" or "Nose down" past it.
    /// </summary>
    public static bool Followed(FlareTry t)
        => t.Frames > 0 && t.AverageDeg <= t.NoseCallDeg / 2 && t.WorstDeg <= Math.Max(t.NoseCallDeg, t.EarPilotWorstDeg);

    public static FlareVerdictKind Kind(FlareTry t)
    {
        if (t.Frames == 0) return FlareVerdictKind.NoMeasure;
        bool hard = t.TouchdownFpm > FirmFpm, earHard = t.EarPilotFpm > FirmFpm, followed = Followed(t);
        if (!hard) return followed ? FlareVerdictKind.GoodFollowed : FlareVerdictKind.GoodOffCue;
        if (followed) return earHard ? FlareVerdictKind.GuidanceHard : FlareVerdictKind.EarlierHard;
        return earHard ? FlareVerdictKind.BothHard : FlareVerdictKind.FollowingHard;
    }

    public static string Compose(FlareTry t)
    {
        string fpm = Fpm(t.TouchdownFpm);
        string where = t.Place switch
        {
            TouchdownPlace.BeforeThreshold => $"{Ft(-t.PastThresholdFt)} feet before the threshold",
            TouchdownPlace.PastRunwayEnd => $"{Ft(t.PastThresholdFt)} feet past the threshold, past the runway's end",
            TouchdownPlace.BesideRunway => $"{Ft(t.PastThresholdFt)} feet past the threshold, off the side of the runway",
            _ => $"{Ft(t.PastThresholdFt)} feet past the threshold",
        };
        string landing = $"Touchdown {fpm} feet per minute, {where}.";
        if (t.Frames == 0) return landing + " Nothing to measure below 50 feet.";

        string side = Math.Abs(t.MeanSignedDeg) < 0.25 ? "" : t.MeanSignedDeg > 0 ? ", mostly above it" : ", mostly below it";
        string follow = $"Last 50 feet, your nose was {Deg(t.AverageDeg)} degrees off the cue on average, {Deg(t.WorstDeg)} at most{side}.";
        string ear = Fpm(t.EarPilotFpm);
        string verdict = Kind(t) switch
        {
            FlareVerdictKind.GoodFollowed => "Good landing, on the cue.",
            FlareVerdictKind.GoodOffCue => "Good landing, off the cue.",
            FlareVerdictKind.GuidanceHard => $"You followed the cue, and the ear pilot lands this start hard too, at {ear}: it was the guidance.",
            FlareVerdictKind.EarlierHard => $"You followed the cue down low, and the ear pilot lands this start at {ear}: the difference came above 50 feet.",
            FlareVerdictKind.FollowingHard => $"The ear pilot lands this start at {ear}: it was the following.",
            FlareVerdictKind.BothHard => $"The ear pilot lands this start hard too, at {ear}: both the guidance and the following.",
            _ => "",
        };
        return $"{landing} {follow} {verdict}";
    }

    /// <summary>The try as one log line, invariant numbers: <c>TRY|scenario|key=value|...</c>.</summary>
    public static string LogLine(string scenario, FlareTry t, double flareStartWheelFt, double touchdownKt, double maxBalloonFt, bool powerAdded)
        => string.Join('|',
            "TRY", scenario,
            $"touchdownFpm={Num(t.TouchdownFpm, "0")}",
            $"pastThresholdFt={Num(t.PastThresholdFt, "0")}",
            $"place={t.Place}",
            $"avgOffCueDeg={Num(t.AverageDeg, "0.00")}",
            $"worstOffCueDeg={Num(t.WorstDeg, "0.00")}",
            $"meanSignedDeg={Num(t.MeanSignedDeg, "0.00")}",
            $"frames={t.Frames.ToString(Inv)}",
            $"earPilotFpm={Num(t.EarPilotFpm, "0")}",
            $"earPilotWorstDeg={Num(t.EarPilotWorstDeg, "0.00")}",
            $"flareStartWheelFt={Num(flareStartWheelFt, "0")}",
            $"touchdownKt={Num(touchdownKt, "0")}",
            $"maxBalloonFt={Num(maxBalloonFt, "0")}",
            $"powerAdded={powerAdded}",
            $"verdict={Kind(t)}");

    private static string Num(double v, string f) => double.IsNaN(v) ? "NA" : v.ToString(f, Inv);
    // Rounded to 10, as a pilot reads them; grouped with a comma whatever the PC's culture.
    private static string Fpm(double v) => (Math.Round(v / 10.0) * 10).ToString("#,0", Inv);
    private static string Ft(double v) => (Math.Round(v / 10.0) * 10).ToString("#,0", Inv);
    private static string Deg(double v) => v.ToString("0.0", Inv);
}

/// <summary>
/// The game controller's stick, as a real aircraft's: deflection commands a pitch or roll RATE, which the trainer
/// integrates into the attitude, never an attitude itself. Let go, the rate falls to nothing and the attitude holds.
/// </summary>
static class StickMapping
{
    /// <summary>
    /// Full aft stick: 5°/s nose up. The C680's recorded pilot pitched at about 3°/s in the flare (KJFK 13L,
    /// <c>ApproachAircraftSpecs</c>, which the arrows' ramp tops out at), so that rate sits at 60 % of the stick's
    /// travel, with room past it to stop a balloon.
    /// </summary>
    public const double PitchRateFullDegS = 5.0;

    /// <summary>Full aileron: 10°/s of roll, twice the 5°/s the recorded pilot rolled at on final (<c>ApproachAircraftSpecs</c>).</summary>
    public const double RollRateFullDegS = 10.0;

    /// <summary>How fast the pitch rate follows the stick (the short period, a first-order lag), s; a judgement for a business jet at approach speed.</summary>
    public const double PitchResponseS = 0.3;

    /// <summary>How fast the roll rate follows the stick (the roll mode), s; a judgement.</summary>
    public const double RollResponseS = 0.5;

    /// <summary>The centre deadzone, a fraction of half the travel: small, so a gentle touch is felt.</summary>
    public const double DeadzoneFrac = 0.05;

    /// <summary>At start, a stick resting further than this from its centre is said once.</summary>
    public const double OffCentreFrac = 0.10;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>A raw axis reading in its own range as −1 (the minimum) to +1 (the maximum), 0 at the middle.</summary>
    public static double Normalize(int raw, int min, int max)
        => max <= min ? 0 : Math.Clamp(2.0 * (raw - (double)min) / (max - (double)min) - 1.0, -1.0, 1.0);

    /// <summary>
    /// The deflection the model gets: nothing inside the deadzone, then rising from 0 at its edge to 1 at full
    /// travel, so no step is felt leaving it.
    /// </summary>
    public static double Deflection(double normalized, double deadzone = DeadzoneFrac)
    {
        double a = Math.Abs(normalized);
        if (double.IsNaN(a) || a <= deadzone) return 0;
        return Math.Sign(normalized) * Math.Min(1.0, (a - deadzone) / (1.0 - deadzone));
    }

    /// <summary>
    /// What a stick resting off its centre reads, said once at start; null when it rests near enough.
    /// <paramref name="pitchAft"/> + is aft (the stick's maximum), <paramref name="rollRight"/> + is right, both −1 to 1.
    /// </summary>
    public static string? OffCentreNote(double pitchAft, double rollRight)
    {
        var parts = new List<string>();
        if (Math.Abs(pitchAft) > OffCentreFrac) parts.Add($"{Percent(pitchAft)} percent {(pitchAft > 0 ? "aft" : "forward")}");
        if (Math.Abs(rollRight) > OffCentreFrac) parts.Add($"{Percent(rollRight)} percent {(rollRight > 0 ? "right" : "left")}");
        if (parts.Count == 0) return null;
        return $"The stick rests {string.Join(" and ", parts)} of centre. Let go of it; if it stays there, calibrate it in Windows' game controller settings.";
    }

    /// <summary>A fraction as a whole percent, invariant (CORE-21).</summary>
    public static string Percent(double frac) => Math.Round(Math.Abs(frac) * 100).ToString("0", Inv);
}

/// <summary>
/// The rate one stick axis commands, following the stick through a first-order lag: <see cref="Step"/> returns the
/// rate in degrees a second for the next frame.
/// </summary>
sealed class RateResponse
{
    public double FullRateDegS { get; }
    public double ResponseS { get; }
    public double Rate { get; private set; }

    public RateResponse(double fullRateDegS, double responseS)
    {
        FullRateDegS = fullRateDegS;
        ResponseS = responseS;
    }

    /// <summary>The rate a deflection asks for once settled.</summary>
    public double Commanded(double deflection) => Math.Clamp(deflection, -1.0, 1.0) * FullRateDegS;

    /// <summary>The rate after <paramref name="dt"/> seconds at <paramref name="deflection"/>.</summary>
    public double Step(double deflection, double dt)
    {
        double k = ResponseS > 0 ? 1.0 - Math.Exp(-Math.Max(dt, 0) / ResponseS) : 1.0;
        Rate += (Commanded(deflection) - Rate) * k;
        return Rate;
    }

    public void Reset() => Rate = 0;
}

/// <summary>What the throttle lever asks of the model's power.</summary>
public enum PowerCommand { None, Approach, Idle }

/// <summary>
/// A throttle lever over the C680 model's two thrust states (approach power, which holds the speed, and idle): once
/// the lever has moved <see cref="MoveFrac"/> since its last decision, its forward half asks for approach power and
/// its back half for idle. A lever left where it was does nothing, so the flare's own idle holds until the pilot
/// moves it, and a lever resting at idle at the start does not take the approach power away.
/// </summary>
sealed class ThrottleLever
{
    public const double MoveFrac = 0.10, ApproachFromFrac = 0.5;
    private double? _ref;

    /// <summary>The lever's position as 0 (back) to 1 (full forward). Most throttles read their minimum full forward; <paramref name="reversed"/> flips that.</summary>
    public static double ForwardFrac(double normalized, bool reversed)
        => Math.Clamp(reversed ? (normalized + 1.0) / 2.0 : (1.0 - normalized) / 2.0, 0.0, 1.0);

    /// <summary>Takes the lever's position as it is now as the one it has to move from (a new try); null: the next reading is that position.</summary>
    public void Rebase(double? forwardFrac) => _ref = forwardFrac is double f && !double.IsNaN(f) ? f : null;

    public PowerCommand Update(double forwardFrac, bool atIdle)
    {
        if (_ref is not double from) { _ref = forwardFrac; return PowerCommand.None; }
        if (Math.Abs(forwardFrac - from) < MoveFrac) return PowerCommand.None;
        _ref = forwardFrac;
        bool wantIdle = forwardFrac < ApproachFromFrac;
        if (wantIdle == atIdle) return PowerCommand.None;
        return wantIdle ? PowerCommand.Idle : PowerCommand.Approach;
    }
}
