using MSFSBlindAssist.Services;

namespace MSFSBlindAssist.Tests;

public class SlipSoundTests
{
    private const int Rate = 48000;

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.14)]
    [InlineData(-0.14)]
    public void ACentredBallIsSilent(double ball) => Assert.Equal((0f, 0f), SlipSoundState.Map(ball));

    [Fact]
    public void MoreSlipIsLouderAndFurtherToTheSide()
    {
        var small = SlipSoundState.Map(0.25);
        var large = SlipSoundState.Map(0.5);
        Assert.InRange(small.SideDeg, SlipSoundState.MinSideDeg, SlipSoundState.MaxSideDeg);
        Assert.True(large.SideDeg > small.SideDeg);
        Assert.True(large.Level > small.Level);
        Assert.Equal(((float)SlipSoundState.MaxSideDeg, 1f), SlipSoundState.Map(1.0));
        Assert.Equal((-(float)SlipSoundState.MaxSideDeg, 1f), SlipSoundState.Map(-1.0));
    }

    [Theory]
    [InlineData(1.0)]
    [InlineData(-1.0)]
    public void TheBallsSideIsLouderAndHeardFirst(double ball)
    {
        // One click per 1000 samples, measured once the glide has settled.
        var click = new float[1000];
        click[0] = 1f;
        float[] output = Render(new SlipSoundLoop(click, Rate), ball, Rate / 2);

        int start = (output.Length / 2 / 1000 - 1) * 1000;
        int near = ball > 0 ? 1 : 0;
        float nearPeak = Peak(output, start, near);
        float farPeak = Peak(output, start, 1 - near);
        Assert.True(nearPeak > 2 * farPeak);
        Assert.Equal(start, Onset(output, start, near, nearPeak));
        Assert.InRange(Onset(output, start, 1 - near, farPeak) - start, 27, 29); // 0.58 ms at 75 degrees
    }

    [Fact]
    public void ItFadesOutWhenTheBallStopsUpdating()
    {
        var state = new SlipSoundState { Volume = 1f };
        state.SetBall(1.0, nowMs: 1000);
        Assert.Equal(1f, state.Target(1000 + SlipSoundState.StaleMs).Gain);
        Assert.Equal(0f, state.Target(1001 + SlipSoundState.StaleMs).Gain);
    }

    [Theory]
    [InlineData(44100)]
    [InlineData(48000)]
    [InlineData(192000)]
    public void TheShippedRecordingPlaysAtAnyRateWithoutClipping(int rate)
    {
        SlipSoundLoop loop = SlipSoundLoop.LoadEmbedded();
        Assert.True(loop.Samples.Length > loop.SampleRate);

        // Longer than the recording, so the repeat is covered.
        float[] output = Render(loop, 1.0, rate * 6, rate);
        Assert.True(output.Max(Math.Abs) is > 0.05f and <= 1f);
    }

    private static float[] Render(SlipSoundLoop loop, double ball, int frames, int rate = Rate)
    {
        var state = new SlipSoundState { Volume = 1f };
        // Dated ahead, so a slow test machine cannot let it go stale.
        state.SetBall(ball, Environment.TickCount64 + 60_000);
        var provider = new BinauralLoopProvider(loop, state, rate);
        var output = new float[frames * 2];
        Assert.Equal(output.Length, provider.Read(output, 0, output.Length));
        return output;
    }

    private static float Peak(float[] output, int start, int channel)
        => Enumerable.Range(start, 1000).Max(f => Math.Abs(output[f * 2 + channel]));

    // The arrival, not the peak: the filters move the peak a few samples.
    private static int Onset(float[] output, int start, int channel, float peak)
        => Enumerable.Range(start, 1000).First(f => Math.Abs(output[f * 2 + channel]) > peak * 0.1f);
}
