namespace MSFSBlindAssist.Services;

/// <summary>Which way the flare's spoken cue asks the nose.</summary>
internal enum VisualGuidanceNoseCall { None, Up, Down }

/// <summary>
/// The flare's spoken direction (VG-33, 2026-12-14): "Nose up" or "Nose down" when the pitch is
/// <c>callDeg</c> or more off the flare's cue, said the update it gets there, again when it changes side, and
/// again every <c>repeatS</c> while it stays; armed again once back within half of it. The one tone says which
/// way only by sitting above or below a centre the pilot has to remember; on the C680 at KMIA 09 the pilot held
/// 7° for eight seconds against a tone asking 3.5° down, so the way is also said in words.
/// </summary>
internal sealed class VisualGuidanceNoseCallGate
{
    private VisualGuidanceNoseCall last = VisualGuidanceNoseCall.None;
    private double sinceS;

    public void Reset() { last = VisualGuidanceNoseCall.None; sinceS = 0; }

    /// <summary>Another line said the same thing this update ("Sinking" is a nose-up call): the repeat counts from now.</summary>
    public void Said(VisualGuidanceNoseCall call) { last = call; sinceS = 0; }

    /// <param name="pitchErrorDeg">The cue less the pitch flown: + asks the nose up.</param>
    /// <param name="frameSeconds">The measured frame time (VG-20).</param>
    /// <returns>The call to say this update, or None.</returns>
    public VisualGuidanceNoseCall Next(double pitchErrorDeg, double frameSeconds, double callDeg, double repeatS)
    {
        if (!double.IsFinite(pitchErrorDeg) || !(callDeg > 0)) return VisualGuidanceNoseCall.None;
        sinceS += double.IsFinite(frameSeconds) && frameSeconds > 0 ? frameSeconds : 0;
        double abs = Math.Abs(pitchErrorDeg);
        if (abs < callDeg * 0.5) { last = VisualGuidanceNoseCall.None; return VisualGuidanceNoseCall.None; }
        if (abs < callDeg) return VisualGuidanceNoseCall.None;
        var want = pitchErrorDeg > 0 ? VisualGuidanceNoseCall.Up : VisualGuidanceNoseCall.Down;
        if (want == last && sinceS < repeatS) return VisualGuidanceNoseCall.None;
        last = want;
        sinceS = 0;
        return want;
    }
}

/// <summary>
/// "Add power" in the flare (VG-33, 2026-12-14): the ground speed has fallen <c>lossKt</c> or more under the speed
/// at the flare's start with the wheels still above <c>wheelFt</c>. Once per flare. Visual guidance gives no speed
/// cue; this is the one case where the attitude alone cannot save the landing: at idle 80 ft up the C680 lost 24 kt
/// before the runway (KMIA 09), and no attitude holds a 150 fpm sink at that speed.
/// </summary>
internal static class VisualGuidanceAddPower
{
    public static bool Due(double startGsKt, double gsKt, double wheelHeightFt, double lossKt, double wheelFt)
        => double.IsFinite(startGsKt) && double.IsFinite(gsKt) && double.IsFinite(wheelHeightFt)
           && startGsKt - gsKt >= lossKt && wheelHeightFt > wheelFt;
}
