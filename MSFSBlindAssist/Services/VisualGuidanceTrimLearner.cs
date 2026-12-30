namespace MSFSBlindAssist.Services;

/// <summary>
/// The aircraft's own trim, learned (visual guidance redesign, piece 4): its pitch minus its flight
/// path angle, smoothed over about 20 s, so a push or a pull barely moves it. The vertical cue is
/// desired pitch = this trim − the target descent angle (VG-25): never the vertical speed's
/// instantaneous rate of change, never the live angle of attack. The flight path angle is
/// atan(vertical speed / ground speed), smoothed over about 1 s.
///
/// Starts from the manager's one fixed value (6°, no aircraft sets it); the first sample (ground speed 40 kt or
/// more, pitch minus flight path between −5° and 20°) replaces it outright (plan decision 2), and fades at
/// the start-up time constant (6 s) until the learner has run that long, then ever more slowly up to the full one.
/// </summary>
internal sealed class VisualGuidanceTrimLearner
{
    /// <summary>A sample outside this band (pitch minus flight path, degrees) is a sim glitch and skipped.</summary>
    public const double MinValidDeg = -5.0, MaxValidDeg = 20.0;

    private readonly VisualGuidanceVerticalTuning _tuning;
    private double? _pathAngle;
    private double _learnedS;   // seconds of samples taken since the first one

    public VisualGuidanceTrimLearner(double startDeg, VisualGuidanceVerticalTuning tuning)
    {
        TrimDeg = startDeg;
        _tuning = tuning;
    }

    /// <summary>The learned trim, degrees: pitch minus flight path.</summary>
    public double TrimDeg { get; private set; }

    /// <summary>The smoothed flight path angle, degrees, + climbing; 0 before the first sample.</summary>
    public double PathAngleDeg => _pathAngle ?? 0.0;

    /// <summary>True once a sample has replaced the starting guess.</summary>
    public bool HasData { get; private set; }

    /// <summary>
    /// The indicated airspeed the trim was learned at, kt, smoothed with it (the trim goes with the speed squared, and
    /// lags it alike); NaN while no speed is given (an aircraft whose flare does not hold off, VG-37).
    /// </summary>
    public double TrimSpeedKt { get; private set; } = double.NaN;

    /// <summary>One update; skipped under <see cref="VisualGuidanceVertical.MinGroundSpeedKt"/> or with no number.</summary>
    public void Update(double pitchDeg, double vsFpm, double gsKt, double frameSeconds)
    {
        if (!(gsKt >= VisualGuidanceVertical.MinGroundSpeedKt) || !double.IsFinite(pitchDeg) || !double.IsFinite(vsFpm)) return;
        UpdatePathAngle(vsFpm, gsKt, frameSeconds);
        UpdateTrim(pitchDeg, gsKt, frameSeconds);
    }

    /// <summary>
    /// The first half of <see cref="Update"/>: the smoothed flight path alone. The manager runs it on every
    /// update, the flare included, before the phase is decided: the flare starts by the time to touchdown
    /// this gives (stage 6), from the first update after Ctrl+V on.
    /// </summary>
    public void UpdatePathAngle(double vsFpm, double gsKt, double frameSeconds)
    {
        if (!(gsKt >= VisualGuidanceVertical.MinGroundSpeedKt) || !double.IsFinite(vsFpm)) return;
        _pathAngle = VisualGuidanceTiming.Smooth(_pathAngle, VisualGuidanceVertical.FlightPathAngleDeg(vsFpm, gsKt),
            Math.Exp(-1.0 / _tuning.PathAngleTimeConstantS), Dt(frameSeconds));
    }

    /// <summary>
    /// The second half of <see cref="Update"/>: the trim from the pitch and the flight path just read. The
    /// manager skips it in the flare and at touchdown, so the level attitude learned before the flare is held.
    /// </summary>
    public void UpdateTrim(double pitchDeg, double gsKt, double frameSeconds, double airspeedKt = double.NaN)
    {
        if (!(gsKt >= VisualGuidanceVertical.MinGroundSpeedKt) || !double.IsFinite(pitchDeg) || _pathAngle is not double pathAngle) return;
        double sample = pitchDeg - pathAngle;
        if (sample < MinValidDeg || sample > MaxValidDeg) return;
        if (!HasData)
        {
            TrimDeg = sample;
            HasData = true;
            TrimSpeedKt = airspeedKt;
            _learnedS = 0;
            return;
        }
        // The first seconds learn at the start-up time constant, then at the time learned so far, up to the
        // full one: a first sample taken in a pitch change fades as fast as it always did, and never faster
        // (averaging from the first second on followed the pilot's first corrections: in the approach harness
        // 66 runs descended faster, some by 500 fpm).
        double dt = Dt(frameSeconds);
        _learnedS += dt;
        double timeConstantS = Math.Min(_tuning.TrimTimeConstantS, Math.Max(_learnedS, _tuning.TrimStartTimeConstantS));
        double factor = Math.Exp(-1.0 / timeConstantS);
        TrimDeg = VisualGuidanceTiming.Smooth(TrimDeg, sample, factor, dt);
        if (double.IsFinite(airspeedKt))
            TrimSpeedKt = double.IsFinite(TrimSpeedKt) ? VisualGuidanceTiming.Smooth(TrimSpeedKt, airspeedKt, factor, dt) : airspeedKt;
    }

    private static double Dt(double frameSeconds) => double.IsFinite(frameSeconds) ? Math.Max(frameSeconds, 0) : 0;
}
