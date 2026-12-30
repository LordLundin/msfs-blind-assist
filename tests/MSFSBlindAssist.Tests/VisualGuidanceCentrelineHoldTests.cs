using MSFSBlindAssist.Services;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// The bank cue settles on the centreline, not beside it (2026-12-30). The DA40 NG, flown exactly on the cue at KABQ 08,
/// landed 33 to 42 ft right: it needed about 0.4° of left bank to fly straight, which the cue only asked 23 ft right of the
/// line (VG-39), and the magnetic track read 0.25° off the navdata's magnetic course (VG-40).
/// </summary>
public class VisualGuidanceCentrelineHoldTests
{
    private const double Tau = VisualGuidanceCentrelineHold.DefaultTimeConstantS;

    // On final, on the centreline, tracking straight down it, with this bank.
    private static VisualGuidanceTestRig OnFinal(double seconds, double bankDeg, double headingRelDeg = 0, double magneticReadsMoreDeg = 0)
    {
        var rig = new VisualGuidanceTestRig();
        void Fly() => rig.Place(6.0, 0, headingRelDeg, bankDeg: bankDeg, trackRelDeg: 0, magneticReadsMoreDeg: magneticReadsMoreDeg);
        Fly();
        rig.UpdateAt(0);
        rig.FlyFor(seconds, 30, _ => Fly());
        Assert.Equal("Final", rig.Phase);
        return rig;
    }

    [Theory]
    [InlineData(-0.4)]   // left wing down to fly straight: the cue asks left
    [InlineData(0.4)]
    public void An_aircraft_that_flies_straight_with_a_little_bank_is_asked_that_bank_on_the_line(double bankDeg)
        => Assert.InRange(OnFinal(100, bankDeg).Bank, bankDeg - 0.03, bankDeg + 0.03);

    [Fact]
    public void Wings_level_down_the_centreline_asks_no_bank()
        => Assert.InRange(OnFinal(100, 0).Bank, -0.01, 0.01);

    // A crab is no reason for a bank: it reads the ground track's own turn (VG-29 stays).
    [Theory]
    [InlineData(6)]
    [InlineData(-6)]
    public void A_crosswinds_crab_teaches_it_nothing(double crabDeg)
        => Assert.InRange(OnFinal(100, 0, headingRelDeg: crabDeg).Bank, -0.01, 0.01);

    // The sim's magnetic variation is not the navdata's: the true track decides, so on the line the cue asks nothing.
    [Theory]
    [InlineData(-0.25)]   // KABQ 08
    [InlineData(0.35)]    // ESGG 21
    public void The_sims_magnetic_variation_does_not_reach_the_cue(double magneticReadsMoreDeg)
        => Assert.InRange(OnFinal(10, 0, magneticReadsMoreDeg: magneticReadsMoreDeg).Bank, -0.01, 0.01);

    // Right of the line still banks left, and left of it right, whatever it has measured.
    [Theory]
    [InlineData(0.04, -1)]
    [InlineData(-0.04, 1)]
    public void Beside_the_line_the_cue_still_turns_toward_it(double crossNm, int sign)
    {
        var rig = OnFinal(100, -sign * 0.4);
        rig.FlyFor(3, 30, _ => rig.Place(6.0, crossNm, 0, bankDeg: -sign * 0.4));
        Assert.Equal(sign, Math.Sign(rig.Bank));
    }

    private static double Measure(Action<VisualGuidanceCentrelineHold> fly)
    {
        var hold = new VisualGuidanceCentrelineHold();
        fly(hold);
        return hold.BankDeg;
    }

    // Banked for a turn, the aircraft turns: the turn's own bank is no need. 140 kt at 1° turns 0.136° a second.
    [Fact]
    public void A_turn_that_its_bank_explains_teaches_it_nothing()
    {
        double rate = 1.0 * 9.80665 / (140 * 1852 / 3600.0);
        Assert.Equal(0.0, VisualGuidanceCentrelineHold.NeedDeg(1.0, rate, 140), 6);
        Assert.Equal(1.0, VisualGuidanceCentrelineHold.NeedDeg(1.0, 0.0, 140), 6);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    public void It_learns_at_the_same_pace_at_any_frame_rate(int hz)
    {
        double bank = Measure(h => { for (int i = 0; i <= 20 * hz; i++) h.Update(true, 0, -0.5, 80, Tau, 1.0 / hz); });
        Assert.InRange(bank, -0.5 * (1 - Math.Exp(-1)) - 0.005, -0.5 * (1 - Math.Exp(-1)) + 0.005);
    }

    // A jittering track averages out, at the edge of its band too, where taking only the updates that end inside would not.
    [Theory]
    [InlineData(0.0)]
    [InlineData(0.9)]
    [InlineData(-0.9)]
    public void A_jittering_track_is_no_turn(double trackDeg)
    {
        var random = new Random(1);
        double bank = Measure(h =>
        {
            for (int i = 0; i < 60 * 120; i++) h.Update(true, trackDeg + (random.NextDouble() - 0.5) * 0.7, 0, 65, Tau, 1.0 / 60);
        });
        Assert.InRange(bank, -0.12, 0.12);
    }

    [Fact]
    public void It_never_asks_more_than_its_limit()
        => Assert.Equal(-VisualGuidanceCentrelineHold.LimitDeg,
            Measure(h => { for (int i = 0; i < 30 * 200; i++) h.Update(true, 0, -4.5, 80, Tau, 1.0 / 30); }), 6);

    [Theory]
    [InlineData(false, 0.0, -0.5, 80.0)]          // off the line: the capture is a turn
    [InlineData(true, 1.5, -0.5, 80.0)]           // still closing on it
    [InlineData(true, 0.0, -8.0, 80.0)]           // banked hard
    [InlineData(true, 0.0, -0.5, 20.0)]           // taxi speed
    [InlineData(true, double.NaN, -0.5, 80.0)]
    [InlineData(true, 0.0, double.NaN, 80.0)]
    [InlineData(true, 0.0, -0.5, double.NaN)]
    public void Where_it_cannot_tell_it_learns_nothing(bool onTheLine, double trackDeg, double bankDeg, double gsKt)
        => Assert.Equal(0.0, Measure(h => { for (int i = 0; i < 600; i++) h.Update(onTheLine, trackDeg, bankDeg, gsKt, Tau, 1.0 / 30); }));

    [Fact]
    public void A_track_that_jumps_teaches_it_nothing()
        => Assert.Equal(0.0, Measure(h => { h.Update(true, -5, 0, 80, Tau, 0.03); h.Update(true, 0.5, 0, 80, Tau, 0.03); }));

    // In the flare the pilot straightens the nose with the rudder, a slip: what was measured before it stays.
    [Fact]
    public void The_flare_keeps_what_final_measured()
    {
        var rig = OnFinal(100, -0.4);
        void Flare() => rig.Place(0.0, 0, 0, vsFpm: -300, altOffsetFt: -40, bankDeg: 3.0, trackRelDeg: 0);
        Flare();
        rig.FlyFor(3, 30, _ => Flare());
        Assert.Equal("Flare", rig.Phase);
        Assert.InRange(rig.Bank, -0.45, -0.35);
    }
}
