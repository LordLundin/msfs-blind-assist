using NAudio.Wave;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Beeps a tone: on for half of each cycle, off for the other half, at a rate the owner sets
/// lock-free (<see cref="SetRate"/>). A rate of 0 or less plays the tone steady. Each edge is a
/// short linear fade (<see cref="EdgeSeconds"/>) so the gate never clicks; the cycle's phase runs
/// on, so a change of rate never restarts a beep. Visual guidance's one tone beeps faster the
/// further the aircraft is off the attitude it should fly and holds steady on it.
/// </summary>
public sealed class PulseGateProvider : ISampleProvider
{
    /// <summary>The fade at each edge of a beep.</summary>
    public const double EdgeSeconds = 0.006;

    private readonly ISampleProvider source;
    private readonly int channels;
    private readonly double sampleRate;
    private readonly double fadeStep;

    private double rateHz;      // written lock-free by SetRate, read through Volatile
    private double phase;       // 0..1 through the cycle; on in the first half
    private double gain = 1.0;  // the faded gain now

    public PulseGateProvider(ISampleProvider source, double rateHz = 0.0)
    {
        this.source = source;
        channels = Math.Max(1, source.WaveFormat.Channels);
        sampleRate = source.WaveFormat.SampleRate;
        fadeStep = 1.0 / Math.Max(1.0, EdgeSeconds * sampleRate);
        this.rateHz = rateHz;
    }

    public WaveFormat WaveFormat => source.WaveFormat;

    /// <summary>Beeps per second; 0 or less (or not a number) is a steady tone.</summary>
    public void SetRate(double hz) => Volatile.Write(ref rateHz, double.IsFinite(hz) ? hz : 0.0);

    public double Rate => Volatile.Read(ref rateHz);

    public int Read(float[] buffer, int offset, int count)
    {
        int read = source.Read(buffer, offset, count);
        double rate = Volatile.Read(ref rateHz);
        double step = rate > 0 ? rate / sampleRate : 0.0;

        for (int i = 0; i < read; i += channels)
        {
            double wanted = 1.0;
            if (step > 0)
            {
                phase += step;
                if (phase >= 1.0) phase -= Math.Floor(phase);
                wanted = phase < 0.5 ? 1.0 : 0.0;
            }

            if (gain < wanted) gain = Math.Min(wanted, gain + fadeStep);
            else if (gain > wanted) gain = Math.Max(wanted, gain - fadeStep);

            for (int c = 0; c < channels && i + c < read; c++)
                buffer[offset + i + c] = (float)(buffer[offset + i + c] * gain);
        }

        return read;
    }
}
