using System.Collections.Concurrent;
using System.Speech.AudioFormat;
using System.Speech.Synthesis;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Accessibility;

/// <summary>
/// How long a line takes to speak, MEASURED the way VG-1 and VG-21 measure their holds: the line synthesised through
/// System.Speech at Rate 0 (the only SAPI rate the app uses) into a silent audio stream, trailing silence trimmed.
/// The holds add a fifth (<see cref="Margin"/>); <see cref="GuidanceCuePriority"/> adds it to a cue only. Never an
/// estimate from the text, except as <see cref="FallbackSeconds"/> when Windows speech cannot start. Each text is
/// measured once (about 10 to 30 ms, the first about 120) and cached. Checked 2026-12-07 against VG-21's measured
/// lines: "Too high, 1,700 feet above the path" 3.48 s and "Turn onto final in 30 seconds" 2.13 s, the same.
///
/// <para>A screen reader set faster than SAPI's Rate 0 finishes sooner than this says, so a line is held a little
/// longer than it speaks; never shorter.</para>
/// </summary>
internal static class SpokenLength
{
    /// <summary>"Plus about a fifth", as VG-1's holds add to the measured speaking time.</summary>
    internal const double Margin = 1.2;

    // 16 kHz 16-bit mono: enough to find where the voice stops, cheap to scan.
    private const int SampleRate = 16000;
    // A sample above this (of 32,767) is voice; below it, the synthesiser's trailing silence.
    private const int SilenceThreshold = 300;
    private const int CacheMax = 1024;

    private static readonly ConcurrentDictionary<string, double> cache = new();
    private static readonly object synthLock = new();
    private static SpeechSynthesizer? synth;
    private static bool synthFailed;

    /// <summary>The line's voiced length in seconds, as measured (no margin).</summary>
    public static double Seconds(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return 0;
        if (cache.TryGetValue(text, out double cached)) return cached;
        double? measured = Measure(text);
        double seconds = measured ?? FallbackSeconds(text);
        if (cache.Count >= CacheMax) cache.Clear();
        cache[text] = seconds;
        return seconds;
    }

    /// <summary>Starts the measuring voice in the background, so the first line measured in a flare does not wait
    /// for it.</summary>
    public static void WarmUp() => Task.Run(() => Seconds("Flare"));

    /// <summary>
    /// Only when Windows speech cannot start: an upper bound, 0.5 s plus 0.15 s a character, above every line of the
    /// 2026-12-07 landing as measured even with the margin (spelt-out abbreviations and numbers included: "75 knots."
    /// 1.76 s against 1.85, "Advisory: A/I ENGINE COLD L-R" 3.68 against 4.85). Too long holds a line longer, and
    /// can have a line a cue came after taken for cut and said again.
    /// </summary>
    internal static double FallbackSeconds(string text) => string.IsNullOrEmpty(text) ? 0 : 0.5 + 0.15 * text.Length;

    /// <summary>Seconds of voice in a 16-bit mono PCM buffer: up to the last sample above the silence threshold.</summary>
    internal static double VoicedSeconds(byte[] pcm16Mono, int sampleRate)
    {
        int samples = pcm16Mono.Length / 2;
        for (int i = samples - 1; i >= 0; i--)
        {
            int v = Math.Abs((int)BitConverter.ToInt16(pcm16Mono, i * 2));
            if (v > SilenceThreshold) return (i + 1) / (double)sampleRate;
        }
        return 0;
    }

    private static double? Measure(string text)
    {
        lock (synthLock)
        {
            if (synthFailed) return null;
            try
            {
                synth ??= new SpeechSynthesizer { Rate = 0 };
                using var stream = new MemoryStream();
                synth.SetOutputToAudioStream(stream,
                    new SpeechAudioFormatInfo(SampleRate, AudioBitsPerSample.Sixteen, AudioChannel.Mono));
                synth.Speak(text);
                synth.SetOutputToNull();
                return VoicedSeconds(stream.ToArray(), SampleRate);
            }
            catch (Exception ex)
            {
                synthFailed = true;
                try { synth?.Dispose(); } catch { }
                synth = null;
                Log.Warn("Accessibility", $"Speech length cannot be measured ({ex.Message}); using the fallback bound");
                return null;
            }
        }
    }
}
