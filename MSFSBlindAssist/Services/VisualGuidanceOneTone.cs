namespace MSFSBlindAssist.Services;

/// <summary>What visual guidance's one tone plays this frame.</summary>
/// <param name="PitchErrorDeg">The pitch to add (desired − actual): the tone's frequency, above centre to pull up.</param>
/// <param name="BankErrorDeg">The bank to add, right-positive (desired − actual): the tone's pan, toward the side to roll.</param>
/// <param name="PulseHz">Beeps per second; 0 is a steady tone, on target.</param>
/// <param name="OnTarget">Whether the aircraft flies the attitude asked.</param>
public readonly record struct VisualGuidanceOneToneCue(double PitchErrorDeg, double BankErrorDeg, double PulseHz, bool OnTarget);

/// <summary>
/// Visual guidance's one tone (VG-34): a flight director by ear. The tone says the correction,
/// the attitude asked less the attitude flown: its frequency the pitch to add (the centre on
/// target, above it to pull up), its pan the bank to add. A single tone has no second tone to
/// match against, so being on target is its own sound: the tone holds steady; off target it
/// beeps, faster the further off. Entering on target needs both errors inside their tolerance;
/// leaving needs one past <see cref="LeaveFactor"/> times it, so the tone does not flicker at the edge.
/// </summary>
public sealed class VisualGuidanceOneTone
{
    public const double PitchOnTargetDeg = 0.5;
    public const double BankOnTargetDeg = 2.0;
    public const double LeaveFactor = 1.5;
    public const double SlowestPulseHz = 2.0;
    public const double FastestPulseHz = 8.0;

    private bool onTarget;

    /// <summary>
    /// The flare's pitch scale (2026-12-14): the tuning's, never wider than the profile's own, and never under the
    /// on-target tolerance's leaving edge. On the C680's 10° scale a 1° to 3° flare error was 30 to 90 Hz and 2.6 to 3.8
    /// beeps a second, and the pilot could not tell how far or which way.
    /// </summary>
    public static double FlarePitchRangeDeg(double profileRangeDeg, double flareRangeDeg)
    {
        double profile = double.IsFinite(profileRangeDeg) && profileRangeDeg > 0 ? profileRangeDeg : 1.0;
        if (!double.IsFinite(flareRangeDeg) || flareRangeDeg <= 0) return profile;
        return Math.Min(profile, Math.Max(flareRangeDeg, PitchOnTargetDeg * LeaveFactor * 2.0));
    }

    /// <summary>
    /// Whether a sawtooth plays through <see cref="AudioToneGenerator"/>'s 1,200 Hz low-pass in this style. Two
    /// tones keep it, as they always sounded; the one tone plays the sawtooth with its full buzz (2026-12-13).
    /// </summary>
    public static bool SawtoothFiltered(MSFSBlindAssist.Settings.VisualGuidanceToneStyle style)
        => style != MSFSBlindAssist.Settings.VisualGuidanceToneStyle.OneTone;

    /// <summary>Starts a new approach off target.</summary>
    public void Reset() => onTarget = false;

    /// <param name="pitchErrorDeg">Desired pitch − actual pitch.</param>
    /// <param name="bankErrorDeg">Desired bank − actual bank, right-positive.</param>
    /// <param name="pitchRangeDeg">The tone's pitch span (the error at its highest or lowest frequency).</param>
    /// <param name="bankRangeDeg">The tone's pan span (the error at full left or right).</param>
    public VisualGuidanceOneToneCue Update(double pitchErrorDeg, double bankErrorDeg, double pitchRangeDeg, double bankRangeDeg)
    {
        double p = double.IsFinite(pitchErrorDeg) ? pitchErrorDeg : 0.0;
        double b = double.IsFinite(bankErrorDeg) ? bankErrorDeg : 0.0;
        double ap = Math.Abs(p), ab = Math.Abs(b);

        onTarget = onTarget
            ? ap <= PitchOnTargetDeg * LeaveFactor && ab <= BankOnTargetDeg * LeaveFactor
            : ap <= PitchOnTargetDeg && ab <= BankOnTargetDeg;

        double pulse = 0.0;
        if (!onTarget)
        {
            double off = Math.Max(ap / Math.Max(pitchRangeDeg, 0.1), ab / Math.Max(bankRangeDeg, 0.1));
            pulse = SlowestPulseHz + (FastestPulseHz - SlowestPulseHz) * Math.Clamp(off, 0.0, 1.0);
        }

        return new VisualGuidanceOneToneCue(p, b, pulse, onTarget);
    }
}
