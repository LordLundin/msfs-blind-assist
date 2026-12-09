namespace MSFSBlindAssist.Services;

/// <summary>
/// When visual guidance has landed for good and switches itself off (VG-11): the wheels have stayed on the
/// ground <see cref="VisualGuidanceVerticalTuning.TouchdownSettleS"/>, counted on visual guidance's own
/// every-frame SIM ON GROUND over the measured frame time (VG-20), after the aircraft has been airborne since
/// Ctrl+V. A liftoff sooner is a bounce: the count starts again at the next touchdown and guidance flies on in
/// the flare. Pressed on the ground (a preflight test) it never switches off by itself until it has flown.
/// Never gated on the ground speed or anything else: a landing at any speed ends it. Until 2026-12-09 MainForm
/// switched it off on the first airborne-to-ground edge of the 1 Hz SIM_ON_GROUND, which silenced the C680's
/// bounce at ENGM 01L (1.66 s on the ground, then 6 s airborne with no guidance).
/// </summary>
internal sealed class VisualGuidanceTouchdown
{
    private readonly double _settleS;
    private bool _airborneSeen;
    private bool _onGroundBefore;

    public VisualGuidanceTouchdown(double settleS) => _settleS = settleS;

    /// <summary>How long the wheels have been on the ground without a break, s; 0 in the air.</summary>
    public double GroundSeconds { get; private set; }

    /// <summary>True from the update the wheels have stayed down long enough after a flight.</summary>
    public bool Settled => _airborneSeen && GroundSeconds >= _settleS - 1e-9;   // frame times summed in binary

    /// <summary>One update: the wheels on the ground or not, and the frame time since the update before (VG-20).</summary>
    public bool Update(bool onGround, double frameSeconds)
    {
        if (!onGround)
        {
            _airborneSeen = true;
            _onGroundBefore = false;
            GroundSeconds = 0;
            return false;
        }
        // The first ground frame starts the count: the time before it was flown.
        if (_onGroundBefore && double.IsFinite(frameSeconds))
            GroundSeconds += Math.Max(0, frameSeconds);
        _onGroundBefore = true;
        return Settled;
    }
}
