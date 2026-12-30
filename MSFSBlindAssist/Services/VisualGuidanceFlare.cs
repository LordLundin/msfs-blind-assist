namespace MSFSBlindAssist.Services;

/// <summary>
/// The flare (visual guidance redesign, piece 6, as designed with the owner on 2026-11-06): pure
/// arithmetic, no state, no clock. Heights are wheel heights, ft; a sink rate is fpm + down; a descent
/// angle is + down, as the path law's is, so the manager plays desired pitch = learned level attitude −
/// <see cref="DescentDeg"/> of <see cref="TargetSinkFpm"/>.
///
/// The flare starts when the time to touchdown first reaches <see cref="VisualGuidanceVerticalTuning.FlareStartS"/>
/// (under <see cref="VisualGuidanceVerticalTuning.FlareEndWheelFt"/>) or at the profile's flare height,
/// whichever comes first; "Prepare to flare" is due <see cref="VisualGuidanceVerticalTuning.FlarePrepareLeadS"/>
/// before that start and "Flare" <see cref="VisualGuidanceVerticalTuning.FlareCallLeadS"/> before it
/// (<see cref="TimeToStartS"/>). The target sink eases from the aircraft's own at the flare's start to
/// <see cref="VisualGuidanceVerticalTuning.TouchdownSinkFpm"/> at touchdown through the landing assist's own
/// <see cref="LandingGuidanceLaws.FlareTargetVsFpm"/>, so the target is always a descent. The cue adds a lead while the aircraft still sinks faster than the
/// target, so it can briefly sit above the level attitude then; floating or ballooning it is the target's
/// own attitude, asking gently back down (<see cref="CueDeg"/>).
/// The shape (an exponential sink-rate flare from about 4.3 s, 150 fpm at touchdown) is FlyByWire's A320
/// flare law's (flybywiresim/aircraft, GPL-3.0, FmgcOuterLoops.cpp; notes in the redesign's spec
/// folder); we take the idea and its numbers, credited here; the code is ours.
/// </summary>
internal static class VisualGuidanceFlare
{
    private const double FpmPerKt = 101.269;
    private const double D2R = Math.PI / 180.0;

    /// <summary>
    /// The main gear's height above the ground, ft (VG-32): the sim's own height of the datum above the ground
    /// under the aircraft (PLANE ALT ABOVE GROUND) less the profile's datum-to-wheels distance. Where that ground
    /// lies more than <paramref name="groundTrustFt"/> from the threshold's navdata elevation it is not the
    /// runway's (the sea, a valley before a cliff-top runway), and the height above the threshold stands in, as
    /// it does when the sim gives no number. Never the threshold alone: the sim's runway can sit off the
    /// navdata's, ENGM 01L 14.4 ft below it, which started the flare 15 ft high and eased its target to the
    /// touchdown sink with the wheels still 15 ft up (2026-12-09).
    /// </summary>
    public static double WheelHeightFt(double altMslFt, double aglFt, double thresholdElevationFt, double datumToWheelsFt,
        double groundTrustFt)
    {
        double aboveThreshold = altMslFt - thresholdElevationFt;
        bool groundIsRunway = double.IsFinite(aglFt) && Math.Abs(aboveThreshold - aglFt) <= groundTrustFt;
        return (groundIsRunway ? aglFt : aboveThreshold) - datumToWheelsFt;
    }

    private static double Gs(double gsKt)
        => double.IsFinite(gsKt) ? Math.Max(gsKt, VisualGuidanceVertical.MinGroundSpeedKt) : VisualGuidanceVertical.MinGroundSpeedKt;

    /// <summary>The sink rate (fpm, + down) of a flight path angle (degrees, + climbing) at the ground speed (at least 40 kt).</summary>
    public static double SinkFpm(double pathAngleDeg, double gsKt)
        => double.IsFinite(pathAngleDeg) ? -Math.Tan(pathAngleDeg * D2R) * Gs(gsKt) * FpmPerKt : 0.0;

    /// <summary>Seconds to touchdown at this sink: +∞ when level, climbing or not a number; 0 at or under 0 ft.</summary>
    public static double TimeToTouchdownS(double wheelFt, double sinkFpm)
    {
        if (wheelFt <= 0) return 0.0;
        if (!double.IsFinite(wheelFt) || !double.IsFinite(sinkFpm) || sinkFpm <= 0) return double.PositiveInfinity;
        return wheelFt / (sinkFpm / 60.0);
    }

    /// <summary>The flare starts: at the flare height, or under the flare's band with touchdown <see cref="VisualGuidanceVerticalTuning.FlareStartS"/> away.</summary>
    public static bool Starts(double wheelFt, double sinkFpm, double backstopFt, VisualGuidanceVerticalTuning t)
        => wheelFt <= backstopFt
           || (wheelFt <= t.FlareEndWheelFt && TimeToTouchdownS(wheelFt, sinkFpm) <= t.FlareStartS);

    /// <summary>
    /// Seconds until the flare starts at this sink (<see cref="Starts"/>): 0 once it would start, +∞ when
    /// level, climbing or not a number. By time it needs both touchdown <see cref="VisualGuidanceVerticalTuning.FlareStartS"/>
    /// away and the wheels under the flare's band; by height, the wheels at the flare height.
    /// </summary>
    public static double TimeToStartS(double wheelFt, double sinkFpm, double backstopFt, VisualGuidanceVerticalTuning t)
    {
        if (Starts(wheelFt, sinkFpm, backstopFt, t)) return 0.0;
        if (!double.IsFinite(wheelFt) || !double.IsFinite(sinkFpm) || sinkFpm <= 0) return double.PositiveInfinity;
        double ftPerS = sinkFpm / 60.0;
        double byTime = Math.Max(TimeToTouchdownS(wheelFt, sinkFpm) - t.FlareStartS, (wheelFt - t.FlareEndWheelFt) / ftPerS);
        double byHeight = (wheelFt - backstopFt) / ftPerS;
        return Math.Max(0.0, Math.Min(byTime, byHeight));
    }

    /// <summary>"Prepare to flare" is due: the flare <see cref="VisualGuidanceVerticalTuning.FlarePrepareLeadS"/> or less away.</summary>
    public static bool PrepareDue(double wheelFt, double sinkFpm, double backstopFt, VisualGuidanceVerticalTuning t)
        => TimeToStartS(wheelFt, sinkFpm, backstopFt, t) <= t.FlarePrepareLeadS;

    /// <summary>"Flare" is due: the flare <see cref="VisualGuidanceVerticalTuning.FlareCallLeadS"/> or less away, or started.</summary>
    public static bool CallDue(double wheelFt, double sinkFpm, double backstopFt, VisualGuidanceVerticalTuning t)
        => TimeToStartS(wheelFt, sinkFpm, backstopFt, t) <= t.FlareCallLeadS;

    /// <summary>
    /// The profile's time constant, set once at the flare's start, so the target starts at the aircraft's
    /// own sink: h0 × 60 / (s0 − touchdown); +∞ when already sinking at the touchdown rate or less (the
    /// target is then the touchdown rate from the start) or on the ground.
    /// </summary>
    public static double TauS(double wheel0Ft, double sink0Fpm, double touchdownFpm)
        => sink0Fpm > touchdownFpm && wheel0Ft > 0 && double.IsFinite(wheel0Ft) && double.IsFinite(sink0Fpm)
            ? wheel0Ft * 60.0 / (sink0Fpm - touchdownFpm)
            : double.PositiveInfinity;

    /// <summary>The target sink (fpm, + down) at this wheel height: from the start's sink down to the touchdown rate at 0 ft.</summary>
    public static double TargetSinkFpm(double wheelFt, double tauS, double touchdownFpm)
        => -LandingGuidanceLaws.FlareTargetVsFpm(double.IsFinite(wheelFt) ? Math.Max(0, wheelFt) : 0, tauS, touchdownFpm);

    /// <summary>The descent angle (degrees, + down) of a sink rate at the ground speed (at least 40 kt).</summary>
    public static double DescentDeg(double sinkFpm, double gsKt)
        => Math.Atan((double.IsFinite(sinkFpm) ? sinkFpm : 0) / (Gs(gsKt) * FpmPerKt)) / D2R;

    /// <summary>
    /// The flare's cue, degrees nose up: the level attitude minus the target's descent angle, plus
    /// <paramref name="gain"/> times how much steeper the aircraft still descends than the target (its
    /// smoothed descent, never the raw vertical speed: VG-25), so the cue leads the aircraft's lag as
    /// FlyByWire's flare does. Only that way: floating or ballooning (shallower than the target, or
    /// climbing) the cue is the target's own attitude, asking gently back down. Both ways, a balloon at
    /// 30 ft asked 4.7° below the level attitude, a push near the ground (the stage 6 final review). At the
    /// flare's start the two descents are equal, so the cue does not jump; with no reading of the descent
    /// there is no correction.
    /// </summary>
    public static double CueDeg(double levelAttitudeDeg, double targetDescentDeg, double actualDescentDeg, double gain)
        => levelAttitudeDeg - targetDescentDeg
           + (double.IsFinite(actualDescentDeg) && double.IsFinite(gain) ? gain * Math.Max(0.0, actualDescentDeg - targetDescentDeg) : 0.0);

    /// <summary>
    /// How far the flare's attitude ramp has come (VG-27, 2026-12-13): 0 at the flare's start height, 1 at the
    /// ground, along the wheel height raised to <paramref name="power"/> (1 linear, under 1 sooner). Never back:
    /// a balloon keeps the progress it had (<paramref name="previous"/>), so the cue never drops through it.
    /// </summary>
    public static double RampProgress(double previous, double wheelFt, double startWheelFt, double power)
    {
        double prev = double.IsFinite(previous) ? Math.Clamp(previous, 0.0, 1.0) : 0.0;
        if (!double.IsFinite(wheelFt) || !(startWheelFt > 0)) return prev;
        double down = Math.Clamp(1.0 - wheelFt / startWheelFt, 0.0, 1.0);
        double p = double.IsFinite(power) && power > 0 ? Math.Pow(down, power) : down;
        return Math.Max(prev, p);
    }

    /// <summary>
    /// The flare's attitude (VG-27, 2026-12-13): from the cue at the flare's start (<paramref name="startCueDeg"/>,
    /// the approach attitude) to the flare attitude, the level attitude learned before the flare plus the profile's
    /// <paramref name="aboveLevelDeg"/>, as the ramp comes down (<see cref="RampProgress"/>). Once the ramp has passed
    /// the level attitude it never asks below it.
    /// </summary>
    public static double AttitudeDeg(double startCueDeg, double levelAttitudeDeg, double aboveLevelDeg, double progress)
    {
        double flareAttitude = levelAttitudeDeg + (double.IsFinite(aboveLevelDeg) ? aboveLevelDeg : 0.0);
        double start = double.IsFinite(startCueDeg) ? startCueDeg : levelAttitudeDeg;
        double p = double.IsFinite(progress) ? Math.Clamp(progress, 0.0, 1.0) : 0.0;
        return start + (flareAttitude - start) * p;
    }

    /// <summary>
    /// The flare's cue (VG-27, 2026-12-13): the ramped attitude (<see cref="AttitudeDeg"/>), plus <paramref name="gain"/>
    /// times how much steeper the aircraft still descends than the target's descent, only that way (its smoothed descent,
    /// VG-25). The target is a sink that never steepens again (<see cref="TargetSinkNeverSteeper"/>), so a balloon is never
    /// asked down harder. Floating or ballooning there is no correction: the ramp alone, never below the level attitude
    /// once the ramp has passed it.
    /// </summary>
    public static double RampCueDeg(double attitudeDeg, double targetDescentDeg, double actualDescentDeg, double gain)
        => attitudeDeg
           + (double.IsFinite(actualDescentDeg) && double.IsFinite(gain) && double.IsFinite(targetDescentDeg)
               ? gain * Math.Max(0.0, actualDescentDeg - targetDescentDeg) : 0.0);

    /// <summary>
    /// The level attitude at the speed now (VG-27, 2026-12-14): the one learned before the flare at
    /// <paramref name="learnedGsKt"/>, raised as the aircraft slows, since lift goes with the speed squared: the
    /// attitude above the profile's zero-lift attitude grows by (learned speed ÷ speed now)². With no zero-lift
    /// attitude (an aircraft not measured) or no speed it is the learned one. The C680 at KMIA 09 slowed from 113 to
    /// 89 kt at idle in its balloon: its level attitude rose about 3.5°, and a cue built on the learned one asked for
    /// a descent the pilot could not hear as one.
    /// </summary>
    public static double LevelAttitudeAtSpeed(double learnedDeg, double learnedGsKt, double gsKt, double? zeroLiftAttitudeDeg)
    {
        if (zeroLiftAttitudeDeg is not double zero || !double.IsFinite(zero) || !double.IsFinite(learnedDeg) || learnedDeg <= zero
            || !(learnedGsKt > VisualGuidanceVertical.MinGroundSpeedKt) || !(gsKt > VisualGuidanceVertical.MinGroundSpeedKt))
            return learnedDeg;
        double ratio = Math.Clamp(learnedGsKt / gsKt * (learnedGsKt / gsKt), 0.7, 2.0);
        return zero + (learnedDeg - zero) * ratio;
    }

    /// <summary>
    /// How far above the level attitude a flare that holds off ends (VG-37), degrees: from the touchdown sink's attitude
    /// (<paramref name="touchdownDescentDeg"/> under level) at the approach's airspeed to the profile's
    /// <paramref name="aboveLevelDeg"/> once <paramref name="fullLoss"/> of that speed has gone. An aircraft whose speed
    /// does not go (the power left on) so keeps settling at the touchdown sink; asked level flight, it never lands.
    /// </summary>
    public static double HoldOffAboveLevelDeg(double aboveLevelDeg, double touchdownDescentDeg, double approachKt, double nowKt, double fullLoss)
    {
        double lost = approachKt > 0 && fullLoss > 0 && double.IsFinite(nowKt) ? Math.Clamp((1.0 - nowKt / approachKt) / fullLoss, 0.0, 1.0) : 0.0;
        return -touchdownDescentDeg + (aboveLevelDeg + touchdownDescentDeg) * lost;
    }

    /// <summary>
    /// The least sink the flare wants at this wheel height, fpm + down (VG-27, 2026-12-14): the touchdown sink on the
    /// ground, rising with the height over <paramref name="tauS"/> to at most <paramref name="capFpm"/>. An aircraft
    /// floating or ballooning above the runway is asked back down at it: 450 fpm from 80 ft, 270 at 20 ft, 210 at 10 ft.
    /// </summary>
    public static double RecoverySinkFpm(double wheelFt, double touchdownFpm, double tauS, double capFpm)
    {
        double h = double.IsFinite(wheelFt) ? Math.Max(0.0, wheelFt) : 0.0;
        double law = tauS > 0 && double.IsFinite(tauS) ? touchdownFpm + h * 60.0 / tauS : touchdownFpm;
        return Math.Max(touchdownFpm, Math.Min(law, double.IsFinite(capFpm) ? capFpm : law));
    }

    /// <summary>
    /// The flare's cue floating or ballooning (VG-27, 2026-12-14): as the aircraft's sink falls under the recovery sink
    /// (<see cref="RecoverySinkFpm"/>), by <paramref name="bandFpm"/> for the whole of it, the cue comes down from
    /// <paramref name="cueDeg"/> to <paramref name="recoveryAttitudeDeg"/>, the attitude that flies the recovery sink at
    /// the speed now; never up. Sinking at the recovery sink or faster it is the cue unchanged.
    /// </summary>
    public static double BalloonCueDeg(double cueDeg, double recoveryAttitudeDeg, double actualSinkFpm, double recoverySinkFpm, double bandFpm)
    {
        if (!double.IsFinite(actualSinkFpm) || !double.IsFinite(recoveryAttitudeDeg) || !(bandFpm > 0)) return cueDeg;
        double w = Math.Clamp((recoverySinkFpm - actualSinkFpm) / bandFpm, 0.0, 1.0);
        return cueDeg - w * Math.Max(0.0, cueDeg - recoveryAttitudeDeg);
    }

    /// <summary>
    /// The flare's target sink, fpm + down, that never steepens again (VG-27, 2026-12-13): the law's sink at this wheel
    /// height, but never more than the least it has asked since the flare started (<paramref name="leastSoFarFpm"/>,
    /// +∞ at the start), nor than the aircraft's own sink once that is gentler (<paramref name="actualSinkFpm"/>, smoothed),
    /// never under the touchdown sink. So a balloon or a float takes the target to the touchdown sink, and a sink that
    /// builds after it is corrected (<see cref="RampCueDeg"/>). On KJFK 13L (2026-12-13) a balloon to 42 ft took the
    /// law's target back to 528 fpm; held at the start's 400, the harness's C680 still landed the balloon at 330 fpm.
    /// </summary>
    public static double TargetSinkNeverSteeper(double lawSinkFpm, double leastSoFarFpm, double actualSinkFpm, double touchdownFpm)
    {
        double target = double.IsFinite(leastSoFarFpm) ? Math.Min(lawSinkFpm, leastSoFarFpm) : lawSinkFpm;
        if (double.IsFinite(actualSinkFpm)) target = Math.Min(target, Math.Max(actualSinkFpm, touchdownFpm));
        return target;
    }
}
