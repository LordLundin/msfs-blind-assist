namespace MSFSBlindAssist.Services;

/// <summary>What one update of <see cref="VisualGuidanceTouchdown"/> found.</summary>
internal enum VisualGuidanceTouchdownEvent
{
    /// <summary>Nothing changed.</summary>
    None,
    /// <summary>The wheels touched after flying: the tones hand the runway to the rollout cue.</summary>
    Landed,
    /// <summary>Airborne again from the runway above the bounce height: back to the flare with the tones.</summary>
    Bounced,
    /// <summary>Above the flare's band after a touchdown: a go-around or touch-and-go, guidance ends.</summary>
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
/// with its tones; the next touchdown hands over again. Down for <see cref="VisualGuidanceVerticalTuning.BounceStandbyS"/>
/// it ends, as it does climbing above the flare's band (a go-around or touch-and-go, which ROL-7 handles). Under
/// the bounce height a ground bit that drops out is still the runway, so a skip of the oleo never flaps the tones.
/// Pressed on the ground (a preflight test) it never stands by or ends by itself until it has flown. Never
/// gated on the ground speed: a landing at any speed hands over and ends it. Counted over the measured frame time
/// (VG-20).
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

    /// <summary>One update: SIM ON GROUND, the wheel height (VG-32), the frame time since the update before.</summary>
    public VisualGuidanceTouchdownEvent Update(bool onGround, double wheelFt, double frameSeconds)
    {
        bool aboveBounce = wheelFt > _bounceWheelFt;   // false for a height that is not a number
        bool onRunway = onGround || (Landed && !aboveBounce);
        if (!onRunway)
        {
            _onGroundBefore = false;
            GroundSeconds = 0;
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
