namespace MSFSBlindAssist.Services;

/// <summary>
/// Visual guidance's ground-proximity warnings (2026-12-13, after the C680's dive to 251 ft above the ground 16 nm
/// from KJFK 13L with nothing said): pure arithmetic, no state, no clock. The envelopes are Honeywell's EGPWS
/// (MK V and MK VII EGPWS Pilot Guide, 060-4241-000, Rev H, August 2011): Mode 1's outer "SINKRATE" boundary and
/// the Terrain Clearance Floor. Heights are the main gear's above the sim's own ground (VG-32), standing in for
/// the radio altitude; distances are to the landing threshold (VG-30), standing in for the runway's centre.
/// </summary>
internal static class VisualGuidanceGroundProximity
{
    /// <summary>Mode 1 is not armed above this height, ft (the guide's graph).</summary>
    public const double SinkRateTopFt = 2450.0;
    /// <summary>Mode 1's outer boundary at the ground and at <see cref="SinkRateTopFt"/>, fpm, read off the guide's graph.</summary>
    public const double SinkRateAtGroundFpm = 1000.0, SinkRateAtTopFpm = 4700.0;

    /// <summary>The Terrain Clearance Floor: 400 ft from 4 to 12 nm, 700 ft from 15 nm, rising from the runway (the guide's figure).</summary>
    public const double FloorNearFt = 400.0, FloorNearNm = 4.0, FloorRampFromNm = 12.0, FloorFarFt = 700.0, FloorFarNm = 15.0;

    /// <summary>A further warning comes for each further 20% the height falls inside an envelope (the guide: "for each 20% degradation").</summary>
    public const double RepeatFraction = 0.2;

    /// <summary>The descent rate (fpm, + down) at which Mode 1's "Sink rate" comes at this height; +∞ above its top or with no height.</summary>
    public static double SinkRateLimitFpm(double heightFt)
    {
        if (!double.IsFinite(heightFt) || heightFt > SinkRateTopFt) return double.PositiveInfinity;
        double h = Math.Max(0.0, heightFt);
        return SinkRateAtGroundFpm + (SinkRateAtTopFpm - SinkRateAtGroundFpm) * h / SinkRateTopFt;
    }

    /// <summary>
    /// The distance (nm) the floor is measured at: from the runway, 0 over it (past the landing threshold, less than
    /// <paramref name="runwayLengthNm"/> down it, within half a mile of its centreline), else to the threshold.
    /// </summary>
    public static double FloorDistanceNm(double alongNm, double crossNm, double distanceToThresholdNm, double runwayLengthNm)
        => alongNm <= 0 && alongNm >= -runwayLengthNm && Math.Abs(crossNm) <= 0.5 ? Math.Abs(crossNm) : distanceToThresholdNm;

    /// <summary>The height above the ground (ft) under which "Too low, terrain" comes at this distance from the threshold.</summary>
    public static double TerrainFloorFt(double distanceNm)
    {
        if (!double.IsFinite(distanceNm)) return 0.0;
        double d = Math.Max(0.0, distanceNm);
        if (d <= FloorNearNm) return FloorNearFt * d / FloorNearNm;
        if (d <= FloorRampFromNm) return FloorNearFt;
        if (d <= FloorFarNm) return FloorNearFt + (FloorFarFt - FloorNearFt) * (d - FloorRampFromNm) / (FloorFarNm - FloorRampFromNm);
        return FloorFarFt;
    }
}

/// <summary>
/// An envelope warning's calls ("Sink rate", "Too low, terrain"): once on entering the envelope, again for each further
/// <see cref="VisualGuidanceGroundProximity.RepeatFraction"/> the height falls while inside it, and armed again on leaving it.
/// </summary>
internal sealed class VisualGuidanceEnvelopeCall
{
    /// <summary>A repeat waits at least this long after the last call (<see cref="VisualGuidanceVertical.TooLowRepeatS"/>, as
    /// "Too low"), so a fast descent is not a call every few seconds: the harness's jet diving onto the runway at 1,225 fpm
    /// said "Sink rate" three times in 2.6 s, and a 6,000 fpm dive from 3,000 ft 11 lines in 25 s with 3 s.</summary>
    public const double MinRepeatS = VisualGuidanceVertical.TooLowRepeatS;

    private double? _calledAtFt;
    private DateTime _calledAt;

    /// <summary>Inside the envelope now (for F).</summary>
    public bool Inside { get; private set; }

    /// <summary>This update's state; true when the warning is due now.</summary>
    public bool Update(DateTime now, bool inside, double heightFt)
    {
        Inside = inside;
        if (!inside) { _calledAtFt = null; return false; }
        if (_calledAtFt is double at
            && (!(heightFt <= at * (1.0 - VisualGuidanceGroundProximity.RepeatFraction)) || (now - _calledAt).TotalSeconds < MinRepeatS))
            return false;
        _calledAtFt = double.IsFinite(heightFt) ? Math.Max(0.0, heightFt) : 0.0;
        _calledAt = now;
        return true;
    }

    public void Reset() { _calledAtFt = null; Inside = false; }
}

/// <summary>
/// "Too low" against a reference (the path on final, BA's planned descent while vectoring): said once when more than
/// the margin below; once more <see cref="VisualGuidanceVertical.TooLowRepeatS"/> later if still that low; once as the
/// datum comes down through the stable gate if still low, unless said in the last 10 s; again for each further margin
/// lower than when last said, 10 s after it at the soonest (2026-12-13: the C680 at KJFK dived 1,500 ft further under
/// its plan with nothing said);
/// armed again back within <see cref="VisualGuidanceVertical.TooLowRearmFraction"/> of the margin.
/// </summary>
internal sealed class VisualGuidanceTooLowCall
{
    private bool _armed = true;
    private DateTime? _repeatAt, _lastAt;
    private double _lastErrorFt;

    /// <summary>This update: the height error (+ above), the margin (ft, positive), whether the datum just came down through the gate. True when "Too low" is due.</summary>
    public bool Update(DateTime now, double errorFt, double marginFt, bool throughTheGate)
    {
        bool low = errorFt < -marginFt;
        bool say = false;
        if (errorFt > -VisualGuidanceVertical.TooLowRearmFraction * marginFt)
        {
            _armed = true;
            _repeatAt = null;
        }
        if (low && _armed)
        {
            say = true;
            _armed = false;
            _repeatAt = now.AddSeconds(VisualGuidanceVertical.TooLowRepeatS);
        }
        else if (_repeatAt is DateTime due && now >= due)
        {
            say = low;
            _repeatAt = null;
        }
        else if (low && _lastAt is DateTime lastSaid && errorFt <= _lastErrorFt - marginFt
                 && (now - lastSaid).TotalSeconds >= VisualGuidanceVertical.TooLowRepeatS)
            say = true;
        if (!say && throughTheGate && low && (_lastAt is not DateTime last || (now - last).TotalSeconds >= VisualGuidanceVertical.TooLowRepeatS))
            say = true;
        if (say)
        {
            _lastAt = now;
            _lastErrorFt = errorFt;
        }
        return say;
    }

    public void Reset() { _armed = true; _repeatAt = _lastAt = null; _lastErrorFt = 0; }
}
