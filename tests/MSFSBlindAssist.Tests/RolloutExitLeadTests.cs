// When the rollout tone may turn onto the exit ([ROL-45]): RolloutExitGate.LeadsOntoExit and
// LineLeavesCentrelineBefore.
//
// Regression pinned: WSSS 20R, 2026-12-28 (A350). Stopped 921 ft short of V6 the tone asked for 16° left
// at once, the direction of a segment that began at V6; stopped 477 ft short of M7 it asked for 19° right,
// and the pilot followed it off the pavement.

using MSFSBlindAssist.Navigation;

namespace MSFSBlindAssist.Tests;

public class RolloutExitLeadTests
{
    private const double MetresPerFoot = 0.3048;

    [Theory]
    [InlineData(921.0, 0.0)]    // the stop short of V6
    [InlineData(921.0, 17.0)]   // rolling again
    [InlineData(300.0, 18.0)]   // where the high-speed handoff takes over
    [InlineData(477.0, 2.6)]    // the near stop short of M7
    public void Wsss20R_FarShortOfTheExit_TheToneStaysStraight(double feetShort, double groundSpeedKts)
        => Assert.False(RolloutExitGate.LeadsOntoExit(feetShort * MetresPerFoot, groundSpeedKts));

    [Theory]
    [InlineData(30.0, 18.0)]    // 3.2 s to go
    [InlineData(0.0, 18.0)]
    [InlineData(-20.0, 18.0)]   // past it
    [InlineData(14.0, 0.5)]     // barely rolling: the 15 m floor
    public void CloseToTheExit_TheToneLeadsOntoIt(double metresShort, double groundSpeedKts)
        => Assert.True(RolloutExitGate.LeadsOntoExit(metresShort, groundSpeedKts));

    // An aircraft that hands off fast is led from the arm distance, as before the lead existed.
    [Fact]
    public void AtTheToneLineSpeed_TheLeadIsTheArmDistance()
    {
        double armMetres = RolloutExitGate.ExitToneArmFeet * MetresPerFoot;
        Assert.True(RolloutExitGate.LeadsOntoExit(armMetres - 2.0, RolloutExitGate.ToneActiveBelowGroundSpeedKts));
        Assert.False(RolloutExitGate.LeadsOntoExit(armMetres + 2.0, RolloutExitGate.ToneActiveBelowGroundSpeedKts));
    }

    [Theory]
    [InlineData(0.0, -18.6)]
    [InlineData(-0.6, -18.6)]   // V6's node
    [InlineData(3.0, -18.6)]    // scatter to the far side is still "on the centreline"
    public void ANodeOnTheCentreline_IsWhereItsLineLeavesIt(double lateral, double bearing)
        => Assert.Equal(0.0, RolloutExitGate.LineLeavesCentrelineBefore(lateral, bearing));

    // A node by the hold line needs its run-up: 34 m out at 22° is 84 m of runway.
    [Theory]
    [InlineData(34.0, 22.0)]
    [InlineData(-34.0, -22.0)]
    public void ANodeOffToTheSide_AddsItsRunUp(double lateral, double bearing)
        => Assert.Equal(84.2, RolloutExitGate.LineLeavesCentrelineBefore(lateral, bearing), 1);

    [Theory]
    [InlineData(34.0, 90.0)]
    [InlineData(34.0, 130.0)]
    public void ARightAngleLine_NeedsNoRunUp(double lateral, double bearing)
        => Assert.Equal(0.0, RolloutExitGate.LineLeavesCentrelineBefore(lateral, bearing));

    // Beside the runway and parallel to it, of unknown bearing (0), or leading back towards it: nothing says
    // the aircraft should still go straight on, so the tone never holds.
    [Theory]
    [InlineData(31.0, 0.0)]
    [InlineData(31.0, 1.5)]
    [InlineData(34.0, -22.0)]
    public void ALineThatDoesNotLeaveTheCentreline_NeverHoldsTheTone(double lateral, double bearing)
    {
        double before = RolloutExitGate.LineLeavesCentrelineBefore(lateral, bearing);
        Assert.True(double.IsPositiveInfinity(before));
        Assert.True(RolloutExitGate.LeadsOntoExit(280.0 - before, 17.0));
    }
}
