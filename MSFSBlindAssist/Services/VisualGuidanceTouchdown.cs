namespace MSFSBlindAssist.Services;

/// <summary>What one update of <see cref="VisualGuidanceTouchdown"/> found.</summary>
internal enum VisualGuidanceTouchdownEvent
{
    /// <summary>Nothing changed.</summary>
    None,
    /// <summary>The wheels touched after flying: the tones hand the runway to the rollout cue.</summary>
    Landed,
    /// <summary>Airborne again from the runway above the bounce height, without go-around power: back to the flare with the tones.</summary>
    Bounced,
    /// <summary>Airborne after a touchdown with the thrust levers at go-around power: a go-around or touch-and-go, guidance ends.</summary>
    WentAround,
    /// <summary>Above the flare's band after a touchdown without go-around power: guidance ends.</summary>
    ClimbedAway,
    /// <summary>The wheels have stayed down the standby time: no bounce is coming, guidance ends.</summary>
    StandbyOver,
}

/// <summary>
/// Visual guidance at and after touchdown (VG-11). The wheels touching after a flight (visual guidance's own
/// every-frame SIM ON GROUND) is <see cref="VisualGuidanceTouchdownEvent.Landed"/>: the tones fall silent and the
/// rollout cue takes the runway at once, as when visual guidance switched off there. It stands by: airborne again
/// with the wheels above <see cref="LandingFlareAssistManager.BOUNCE_AIRBORNE_GEAR_AGL_FT"/> (5 ft, the height at
/// which the rollout cue ends for a bounce, so the two hand over on the same frame) is a bounce, back to the flare
/// with its tones; the next touchdown hands over again. Airborne after a touchdown with the thrust levers at
/// go-around power (<see cref="IsGoAroundPower"/>) is a go-around or touch-and-go instead, never a bounce: the
/// flare's gentle-descent cue would read as "nose down" through the climb-out. Down for
/// <see cref="VisualGuidanceVerticalTuning.BounceStandbyS"/> it ends, as it does climbing above the flare's band
/// without go-around power. Under the bounce height a ground bit that drops out is still the runway, so a skip of
/// the oleo never flaps the tones. Pressed on the ground (a preflight test) it never stands by or ends by itself
/// until it has flown. Never gated on the ground speed: a landing at any speed hands over and ends it. Counted
/// over the measured frame time (VG-20).
/// </summary>
internal sealed class VisualGuidanceTouchdown
{
    private readonly double _standbyS, _bounceWheelFt, _climbAwayWheelFt;
    private bool _airborneSeen;
    private bool _onGroundBefore;

    public VisualGuidanceTouchdown(double standbyS, double bounceWheelFt, double climbAwayWheelFt)
    {
        _standbyS = standbyS;
        _bounceWheelFt = bounceWheelFt;
        _climbAwayWheelFt = climbAwayWheelFt;
    }

    /// <summary>On the runway after a touchdown, standing by for a bounce: the tones are silent.</summary>
    public bool Landed { get; private set; }

    /// <summary>The wheels have touched since Ctrl+V after a flight.</summary>
    public bool HasLanded { get; private set; }

    /// <summary>How long the wheels have been on the runway since the last touchdown, s; 0 in the air.</summary>
    public double GroundSeconds { get; private set; }

    /// <summary>
    /// Whether the thrust levers are at go-around power: the highest lever reading that is a number at or above
    /// <paramref name="thresholdPercent"/>. A lever not read yet or not a number is left out; with none read it
    /// is not go-around power, so the climb is a bounce as before the go-around was told apart.
    /// </summary>
    public static bool IsGoAroundPower(IEnumerable<double> leverPercents, double thresholdPercent)
    {
        double highest = double.NegativeInfinity;
        foreach (double lever in leverPercents)
            if (double.IsFinite(lever) && lever > highest) highest = lever;
        return highest >= thresholdPercent;
    }

    /// <summary>
    /// One update: SIM ON GROUND, the wheel height (VG-32), the frame time since the update before, and whether
    /// the thrust levers are at go-around power (<see cref="IsGoAroundPower"/>).
    /// </summary>
    public VisualGuidanceTouchdownEvent Update(bool onGround, double wheelFt, double frameSeconds, bool goAroundPower = false)
    {
        bool aboveBounce = wheelFt > _bounceWheelFt;   // false for a height that is not a number
        bool onRunway = onGround || (Landed && !aboveBounce);
        if (!onRunway)
        {
            _onGroundBefore = false;
            GroundSeconds = 0;
            // After a touchdown, airborne at go-around power: a go-around or touch-and-go, from the runway or
            // pushed up after a bounce.
            if (HasLanded && goAroundPower)
            {
                Landed = false;
                return VisualGuidanceTouchdownEvent.WentAround;
            }
            if (Landed)
            {
                Landed = false;
                return VisualGuidanceTouchdownEvent.Bounced;
            }
            if (aboveBounce) _airborneSeen = true;
            return HasLanded && wheelFt > _climbAwayWheelFt ? VisualGuidanceTouchdownEvent.ClimbedAway : VisualGuidanceTouchdownEvent.None;
        }

        // The first ground frame starts the count: the time before it was flown.
        if (_onGroundBefore && double.IsFinite(frameSeconds)) GroundSeconds += Math.Max(0, frameSeconds);
        _onGroundBefore = true;
        if (!_airborneSeen) return VisualGuidanceTouchdownEvent.None;
        if (!Landed)
        {
            Landed = HasLanded = true;
            return VisualGuidanceTouchdownEvent.Landed;
        }
        return GroundSeconds >= _standbyS - 1e-9   // frame times summed in binary
            ? VisualGuidanceTouchdownEvent.StandbyOver : VisualGuidanceTouchdownEvent.None;
    }
}
