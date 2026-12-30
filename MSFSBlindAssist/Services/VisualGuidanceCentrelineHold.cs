namespace MSFSBlindAssist.Services;

/// <summary>
/// The centreline hold (VG-39, 2026-12-30): the bank this aircraft needs to fly straight, measured on final and added to
/// the precision track's cue. That cue asks a bank in proportion to the offset, so an aircraft that needs a little bank to
/// fly straight (a propeller's pull, a rudder out of trim) settled where the two were equal: the DA40 NG, flown exactly on
/// the cue at KABQ 08, needed about 0.4° left and landed 33 to 42 ft right.
///
/// Measured, never wound up from the offset: the bank flown less the bank the track's own turn takes
/// (<see cref="NeedDeg"/>), smoothed. What it measures does not depend on whether, how late or how coarsely the pilot
/// follows the cue. A term that built up with the offset did: in the approach harness a pilot who cannot hear half a degree
/// of bank was carried up to 30 ft further from the line by it. Pure: no clock.
/// </summary>
internal sealed class VisualGuidanceCentrelineHold
{
    /// <summary>The measurement's time constant, s. On the recorded finals 20 s finds the DA40 NG's need within a mile and moves
    /// under 0.2° with the C680's swings in turbulence; 10 s moves twice that, 30 s has not found it at touchdown.</summary>
    public const double DefaultTimeConstantS = 20.0;
    /// <summary>The most bank it asks, degrees: flying straight needs a fraction of a degree, never a turn.</summary>
    public const double LimitDeg = 1.5;
    /// <summary>It measures only with the ground track within this of the course, degrees: turning onto the line the aircraft skids, and reads a need it does not have.</summary>
    public const double TrackDeg = 1.0;
    /// <summary>It measures only with the bank flown under this, degrees.</summary>
    public const double MaxBankDeg = 5.0;
    /// <summary>A track that moves more than this in one update has jumped (a slew, a reload), and teaches nothing.</summary>
    private const double JumpDeg = 2.0;
    /// <summary>The smoothing of the track <see cref="TrackDeg"/> is judged on, per second: about 2 s.</summary>
    private const double TrackSmoothingPerSecond = 0.6;
    private const double MinGroundSpeedKt = 40.0;
    private const double G = 9.80665, MsPerKt = 1852.0 / 3600.0;

    private double? _previousTrackDeg, _smoothedTrackDeg;

    /// <summary>The bank measured so far, degrees, right wing down +.</summary>
    public double BankDeg { get; private set; }

    /// <summary>
    /// The bank flown less the bank that turns the ground track this fast, degrees: 0 for an aircraft that flies straight
    /// wings level. The ground speed and the ground track's own turn, so a crosswind and its crab read nothing. Linear in
    /// the turn (the small angles it is used at): a jittering track then averages out, where the arctangent's bend kept part of it.
    /// </summary>
    public static double NeedDeg(double bankDeg, double trackRateDegS, double gsKt)
        => bankDeg - gsKt * MsPerKt * trackRateDegS / G;

    /// <summary>
    /// Every update before the flare. <paramref name="onTheLine"/>: on the precision track (the capture is a turn).
    /// <paramref name="relativeTrackDeg"/> is the ground track less the course, <paramref name="bankDeg"/> the bank flown,
    /// right wing down +. A reading that is not a number teaches nothing.
    /// </summary>
    public void Update(bool onTheLine, double relativeTrackDeg, double bankDeg, double gsKt, double timeConstantS, double dtS)
    {
        double? previous = _previousTrackDeg;
        _previousTrackDeg = double.IsFinite(relativeTrackDeg) ? relativeTrackDeg : null;
        if (!onTheLine) { _smoothedTrackDeg = null; return; }
        if (previous is not double before || !(dtS > 0) || !(timeConstantS > 0)) return;
        double moved = VisualGuidanceJoin.Normalize(relativeTrackDeg - before);
        if (!(Math.Abs(moved) <= JumpDeg)) { _smoothedTrackDeg = null; return; }
        // The smoothed track decides, not each update's: a jittering track's changes cancel only while every one of them
        // counts, and at the band's edge each update's own track would let some in and leave others out.
        _smoothedTrackDeg = VisualGuidanceTiming.Smooth(_smoothedTrackDeg, relativeTrackDeg, TrackSmoothingPerSecond, dtS);
        if (!(Math.Abs(_smoothedTrackDeg.Value) <= TrackDeg)) return;
        if (!(Math.Abs(bankDeg) <= MaxBankDeg) || !(gsKt >= MinGroundSpeedKt)) return;

        double reading = NeedDeg(bankDeg, moved / dtS, gsKt);
        BankDeg = Math.Clamp(BankDeg + (1.0 - Math.Exp(-dtS / timeConstantS)) * (reading - BankDeg), -LimitDeg, LimitDeg);
    }

    public void Reset()
    {
        BankDeg = 0.0;
        _previousTrackDeg = _smoothedTrackDeg = null;
    }
}
