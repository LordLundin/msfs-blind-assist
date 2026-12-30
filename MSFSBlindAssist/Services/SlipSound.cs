using MSFSBlindAssist.Utils.Logging;
using NAudio.Dsp;
using NAudio.Wave;

namespace MSFSBlindAssist.Services;

/// <summary>
/// Hand fly's slip indicator: a hiss from behind, where the tail is, on the side the slip ball is
/// on, silent when it is centred, so the pilot presses the rudder on the side of the sound. A recorded noise loop, not
/// a tone, so it cannot be mistaken for the attitude or guidance tones it plays beside.
/// Device routing and recovery are <see cref="AudioToneGenerator"/>'s.
/// </summary>
public sealed class SlipSound : AudioToneGenerator
{
    private static readonly Lazy<SlipSoundLoop> Loop = new(SlipSoundLoop.LoadEmbedded);

    private readonly SlipSoundState state;

    public SlipSound(AudioOutputRouter? router = null) : this(new SlipSoundState(), router) { }

    private SlipSound(SlipSoundState state, AudioOutputRouter? router)
        : base(router, rate => new BinauralLoopProvider(Loop.Value, state, rate))
    {
        this.state = state;
    }

    /// <param name="ball">-1 (ball full left) to +1 (full right). Must keep coming: the sound
    /// fades out when it stops (<see cref="SlipSoundState.StaleMs"/>).</param>
    public void SetSlip(double ball) => state.SetBall(ball, Environment.TickCount64);

    /// <param name="volume">0.0 to 1.0</param>
    public void SetVolume(double volume) => state.Volume = (float)Math.Clamp(volume, 0.0, 1.0);
}

/// <summary>What the pilot should hear, written by the UI thread and read by the audio thread.
/// It outlives a device change, which rebuilds the provider.</summary>
internal sealed class SlipSoundState
{
    /// <summary>Ball travel treated as centred. A DA40 climbing at full power on the autopilot sat
    /// at 0.09 to 0.16 in moderate turbulence (2026-12-25).</summary>
    internal const double DeadZone = 0.15;

    /// <summary>Ball travel at which the sound is fully to the side and at full volume.</summary>
    internal const double FullSlip = 0.6;

    /// <summary>Where the sound starts, in degrees off straight behind. Never the middle: the side must be clear from the
    /// first faint hiss.</summary>
    internal const double MinSideDeg = 30.0;

    /// <summary>Where it ends: short of straight out to the side, so it stays behind.</summary>
    internal const double MaxSideDeg = 75.0;

    /// <summary>With no new ball position for this long (the sim stopped sending), fade out.</summary>
    internal const long StaleMs = 500;

    private volatile float ball;
    private volatile float volume;
    private long updatedAt;

    public float Volume { get => volume; set => volume = value; }

    public void SetBall(double value, long nowMs)
    {
        ball = double.IsFinite(value) ? (float)value : 0f;
        Volatile.Write(ref updatedAt, nowMs);
    }

    public (float SideDeg, float Gain) Target(long nowMs)
    {
        if (nowMs - Volatile.Read(ref updatedAt) > StaleMs)
            return (0f, 0f);

        var (side, level) = Map(ball);
        return (side, level * volume);
    }

    /// <summary>Ball position to direction (degrees off straight behind, negative = left) and level (0 to 1).</summary>
    internal static (float SideDeg, float Level) Map(double ball)
    {
        double amount = Math.Clamp((Math.Abs(ball) - DeadZone) / (FullSlip - DeadZone), 0.0, 1.0);
        if (amount <= 0.0)
            return (0f, 0f);

        double side = MinSideDeg + (MaxSideDeg - MinSideDeg) * amount;
        // Square root: a small slip is already audible, and the level still falls to nothing at
        // the dead zone.
        return ((float)(Math.Sign(ball) * side), (float)Math.Sqrt(amount));
    }
}

/// <summary>A mono recording that repeats without a gap.</summary>
internal sealed record SlipSoundLoop(float[] Samples, int SampleRate)
{
    internal static SlipSoundLoop LoadEmbedded()
    {
        try
        {
            var assembly = typeof(SlipSoundLoop).Assembly;
            string name = assembly.GetManifestResourceNames()
                .First(n => n.EndsWith("rudder-slip-loop.wav", StringComparison.OrdinalIgnoreCase));
            using Stream stream = assembly.GetManifestResourceStream(name)!;
            using var reader = new WaveFileReader(stream);
            ISampleProvider source = reader.ToSampleProvider();
            int channels = source.WaveFormat.Channels;

            var samples = new List<float>();
            var buffer = new float[4096 * channels];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                for (int i = 0; i + channels <= read; i += channels)
                {
                    float sum = 0f;
                    for (int c = 0; c < channels; c++) sum += buffer[i + c];
                    samples.Add(sum / channels);
                }
            }

            return new SlipSoundLoop(samples.ToArray(), source.WaveFormat.SampleRate);
        }
        catch (Exception ex)
        {
            Log.Error("Audio", $"Slip sound could not be loaded: {ex.Message}");
            return new SlipSoundLoop(new float[1], 48000);
        }
    }
}

/// <summary>
/// Plays a mono loop from behind the listener, for headphones: the far ear gets the sound later
/// (the extra way round the head, up to about 0.66 ms), quieter and duller (the head's shadow).
/// Those cues are the same in front and behind; behind is told by colour, since the outer ear
/// shades the 3 to 6 kHz range from there while sound around 1 kHz comes through.
/// Direction and level glide, so a change never clicks.
/// </summary>
internal sealed class BinauralLoopProvider : ISampleProvider
{
    /// <summary>The recording is mostly quiet with sharp peaks, and the filters below take more off:
    /// unraised it sat 17 dB under hand fly's tone at a third of full slip, and nobody heard it
    /// (first take-off, 2026-12-25). Raised by this and its peaks rounded off, it matches the tone
    /// there (volume 50% against the tone's 10%).</summary>
    private const float Drive = 4f;

    private const double HeadRadiusM = 0.0875;
    private const double SpeedOfSoundMps = 343.0;
    private const double GlideSeconds = 0.04;
    private const double ShadowCutoffHz = 1500.0;
    private const double ShadowLossAtSide = 0.6; // the far ear at 90 degrees plays at 40%

    private readonly SlipSoundLoop loop;
    private readonly SlipSoundState state;
    private readonly double loopStep;
    private readonly double glide;
    private readonly double shadowCoefficient;
    private readonly BiQuadFilter[] behind;
    private readonly float[] history; // the recent mono signal, for the far ear's delay
    private int historyIndex;
    private double loopPosition;
    private double azimuthRad;
    private double gain;
    private double leftLow;
    private double rightLow;

    public BinauralLoopProvider(SlipSoundLoop loop, SlipSoundState state, int sampleRate)
    {
        this.loop = loop;
        this.state = state;
        WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 2);
        loopStep = (double)loop.SampleRate / sampleRate;
        glide = 1.0 - Math.Exp(-1.0 / (GlideSeconds * sampleRate));
        shadowCoefficient = 1.0 - Math.Exp(-2.0 * Math.PI * ShadowCutoffHz / sampleRate);
        behind =
        [
            BiQuadFilter.PeakingEQ(sampleRate, 1100f, 0.8f, 4f),
            BiQuadFilter.PeakingEQ(sampleRate, 4500f, 0.8f, -12f),
            BiQuadFilter.HighShelf(sampleRate, 8000f, 0.7f, -6f),
        ];
        history = new float[(int)Math.Ceiling(FarEarDelaySeconds(Math.PI / 2) * sampleRate) + 2];
    }

    public WaveFormat WaveFormat { get; }

    /// <summary>Woodworth's formula for a spherical head.</summary>
    internal static double FarEarDelaySeconds(double azimuthRad)
    {
        double a = Math.Abs(azimuthRad);
        return HeadRadiusM / SpeedOfSoundMps * (a + Math.Sin(a));
    }

    public int Read(float[] buffer, int offset, int count)
    {
        var (sideDeg, targetGain) = state.Target(Environment.TickCount64);
        double targetAzimuth = sideDeg * Math.PI / 180.0;

        int frames = count / 2;
        for (int i = 0; i < frames; i++)
        {
            // Silence keeps the last direction, so a fade-out never sweeps through the middle.
            if (targetGain > 0f)
                azimuthRad += (targetAzimuth - azimuthRad) * glide;
            gain += (targetGain - gain) * glide;

            float sample = NextLoopSample();
            foreach (BiQuadFilter filter in behind) sample = filter.Transform(sample);
            history[historyIndex] = MathF.Tanh(sample * Drive);
            double near = history[historyIndex];
            double far = Delayed(FarEarDelaySeconds(azimuthRad) * WaveFormat.SampleRate);
            historyIndex = (historyIndex + 1) % history.Length;

            // 0 straight behind, 1 at the side.
            double side = Math.Abs(Math.Sin(azimuthRad));
            double coefficient = 1.0 - side * (1.0 - shadowCoefficient);
            double farGain = 1.0 - side * ShadowLossAtSide;
            bool fromRight = azimuthRad >= 0;

            // Both ears keep their filter running, so changing sides does not click.
            double left = fromRight ? far : near;
            double right = fromRight ? near : far;
            leftLow += (left - leftLow) * (fromRight ? coefficient : 1.0);
            rightLow += (right - rightLow) * (fromRight ? 1.0 : coefficient);

            buffer[offset + i * 2] = (float)(leftLow * gain * (fromRight ? farGain : 1.0));
            buffer[offset + i * 2 + 1] = (float)(rightLow * gain * (fromRight ? 1.0 : farGain));
        }

        return frames * 2;
    }

    private float NextLoopSample()
    {
        int i = (int)loopPosition;
        float a = loop.Samples[i];
        float b = loop.Samples[(i + 1) % loop.Samples.Length];
        float value = a + (b - a) * (float)(loopPosition - i);

        loopPosition += loopStep;
        while (loopPosition >= loop.Samples.Length) loopPosition -= loop.Samples.Length;
        return value;
    }

    private double Delayed(double samples)
    {
        int whole = (int)samples;
        double fraction = samples - whole;
        float a = history[(historyIndex - whole + history.Length) % history.Length];
        float b = history[(historyIndex - whole - 1 + 2 * history.Length) % history.Length];
        return a + (b - a) * fraction;
    }
}
