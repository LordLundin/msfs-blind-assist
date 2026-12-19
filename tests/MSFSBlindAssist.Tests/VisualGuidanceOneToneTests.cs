using MSFSBlindAssist.Services;
using MSFSBlindAssist.Settings;
using NAudio.Wave;
using Xunit;

namespace MSFSBlindAssist.Tests;

/// <summary>Visual guidance's one tone (VG-34) and the beep gate it plays through.</summary>
public class VisualGuidanceOneToneTests
{
    private const double PitchRange = 6.0, BankRange = 5.0;

    [Fact]
    public void Says_the_correction_pull_up_is_above_centre_roll_right_is_right()
    {
        var tone = new VisualGuidanceOneTone();
        var cue = tone.Update(pitchErrorDeg: 2.0, bankErrorDeg: 4.0, PitchRange, BankRange);
        Assert.Equal(2.0, cue.PitchErrorDeg);   // desired above actual: higher tone, pull up
        Assert.Equal(4.0, cue.BankErrorDeg);    // more right bank asked: pan right
        Assert.False(cue.OnTarget);
        Assert.True(cue.PulseHz > 0);
    }

    [Fact]
    public void Steady_on_target_and_beeps_faster_the_further_off()
    {
        var tone = new VisualGuidanceOneTone();
        Assert.Equal(0.0, tone.Update(0.2, 1.0, PitchRange, BankRange).PulseHz);

        double near = new VisualGuidanceOneTone().Update(1.0, 0, PitchRange, BankRange).PulseHz;
        double far = new VisualGuidanceOneTone().Update(4.0, 0, PitchRange, BankRange).PulseHz;
        double past = new VisualGuidanceOneTone().Update(20.0, 0, PitchRange, BankRange).PulseHz;
        Assert.InRange(near, VisualGuidanceOneTone.SlowestPulseHz, far);
        Assert.True(far > near);
        Assert.Equal(VisualGuidanceOneTone.FastestPulseHz, past);
    }

    [Fact]
    public void Either_axis_off_target_beeps()
    {
        Assert.False(new VisualGuidanceOneTone().Update(0.0, 3.0, PitchRange, BankRange).OnTarget);
        Assert.False(new VisualGuidanceOneTone().Update(-0.8, 0.0, PitchRange, BankRange).OnTarget);
    }

    [Fact]
    public void On_target_holds_until_past_the_wider_edge()
    {
        var tone = new VisualGuidanceOneTone();
        Assert.False(tone.Update(0.6, 0, PitchRange, BankRange).OnTarget);   // not yet in
        Assert.True(tone.Update(0.4, 0, PitchRange, BankRange).OnTarget);    // in
        Assert.True(tone.Update(0.7, 0, PitchRange, BankRange).OnTarget);    // inside 1.5x: stays
        Assert.False(tone.Update(0.8, 0, PitchRange, BankRange).OnTarget);   // past it: out
        Assert.False(tone.Update(0.6, 0, PitchRange, BankRange).OnTarget);   // and needs 0.5 again
    }

    [Fact]
    public void Reset_starts_off_target_and_bad_numbers_are_centred()
    {
        var tone = new VisualGuidanceOneTone();
        Assert.True(tone.Update(0, 0, PitchRange, BankRange).OnTarget);
        tone.Reset();
        Assert.False(tone.Update(0.7, 0, PitchRange, BankRange).OnTarget);

        var nan = new VisualGuidanceOneTone().Update(double.NaN, double.PositiveInfinity, PitchRange, BankRange);
        Assert.Equal(0.0, nan.PitchErrorDeg);
        Assert.Equal(0.0, nan.BankErrorDeg);
        Assert.True(nan.OnTarget);
    }

    [Fact]
    public void One_tone_is_the_default()
        => Assert.Equal(VisualGuidanceToneStyle.OneTone, new UserSettings().VisualGuidanceToneStyle);

    // Two tones keep the sawtooth's low-pass, the sound they always had; only the one tone plays it unfiltered.
    [Fact]
    public void Only_the_one_tone_plays_the_sawtooth_unfiltered()
    {
        foreach (VisualGuidanceToneStyle style in Enum.GetValues<VisualGuidanceToneStyle>())
            Assert.Equal(style != VisualGuidanceToneStyle.OneTone, VisualGuidanceOneTone.SawtoothFiltered(style));
    }

    private sealed class Ones : ISampleProvider
    {
        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(48000, 2);
        public int Read(float[] buffer, int offset, int count)
        {
            for (int i = 0; i < count; i++) buffer[offset + i] = 1f;
            return count;
        }
    }

    private static float[] Play(PulseGateProvider gate, int frames)
    {
        var buf = new float[frames * 2];
        gate.Read(buf, 0, buf.Length);
        return buf;
    }

    [Fact]
    public void Gate_at_rate_zero_plays_the_tone_untouched()
    {
        var buf = Play(new PulseGateProvider(new Ones()), 4800);
        Assert.All(buf, s => Assert.Equal(1f, s));
    }

    [Fact]
    public void Gate_beeps_half_on_half_off_at_its_rate_with_both_channels_together()
    {
        var gate = new PulseGateProvider(new Ones(), rateHz: 4.0);
        var buf = Play(gate, 48000);   // one second: four beeps
        int on = 0, off = 0;
        for (int f = 0; f < 48000; f++)
        {
            Assert.Equal(buf[2 * f], buf[2 * f + 1]);
            if (buf[2 * f] > 0.99f) on++;
            else if (buf[2 * f] < 0.01f) off++;
        }
        Assert.InRange(on, 22000, 24500);
        Assert.InRange(off, 22000, 24500);

        int rises = 0;
        for (int f = 1; f < 48000; f++)
            if (buf[2 * (f - 1)] < 0.5f && buf[2 * f] >= 0.5f) rises++;
        Assert.InRange(rises, 3, 4);
    }

    [Fact]
    public void Gate_edges_fade_and_never_click()
    {
        var buf = Play(new PulseGateProvider(new Ones(), rateHz: 8.0), 48000);
        double fadeStep = 1.0 / (PulseGateProvider.EdgeSeconds * 48000);
        for (int f = 1; f < 48000; f++)
            Assert.True(Math.Abs(buf[2 * f] - buf[2 * (f - 1)]) <= fadeStep + 1e-6);
    }

    [Fact]
    public void Gate_back_to_steady_fades_up_and_stays_on()
    {
        var gate = new PulseGateProvider(new Ones(), rateHz: 4.0);
        Play(gate, 9000);           // into the off half of the first beep
        gate.SetRate(0);
        var buf = Play(gate, 4800);
        Assert.Equal(1f, buf[^1]);
        gate.SetRate(double.NaN);
        Assert.Equal(0.0, gate.Rate);
    }
}
