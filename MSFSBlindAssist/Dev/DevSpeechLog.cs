using System.Globalization;
using System.Text;
using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// Thread-safe ring buffer of the lines the app handed to its announcer, so the developer
/// driver (which cannot hear the screen reader) can read back what was said. Every line has
/// a stable, ever-increasing index; a reader passes the cursor it was last given and gets
/// only what is new, even after older lines have been evicted. Every line can also go to a
/// sink as it arrives (the server's speech file), so a flight nobody polled is still on disk.
/// </summary>
internal sealed class DevSpeechLog
{
    /// <summary>
    /// Lines kept in memory. A 2-hour flight spoke about 2,400 lines (2026-12-23), so this holds
    /// a day of flying; the ring is one array of small structs, the texts are the cost (a few MB).
    /// </summary>
    public const int DefaultCapacity = 50000;

    private readonly record struct Entry(DateTime Time, SpeechKind Kind, string Text);

    private readonly object _lock = new();
    private readonly Entry[] _ring;
    private readonly Action<string>? _sink;
    private int _start;  // position in _ring of the oldest line kept
    private int _count;
    private long _base;  // global index of the oldest line kept

    /// <param name="sink">
    /// Gets every recorded line as <c>index kind: text</c> (no time: the sink stamps its own),
    /// in index order. It is called under the log's lock, so it must not block.
    /// </param>
    public DevSpeechLog(int capacity = DefaultCapacity, Action<string>? sink = null)
    {
        _ring = new Entry[Math.Max(1, capacity)];
        _sink = sink;
    }

    /// <summary>The index the next line will receive; pass it as <c>since</c> to wait for new lines only.</summary>
    public long Next
    {
        get { lock (_lock) return _base + _count; }
    }

    public void Add(SpeechKind kind, string text, DateTime time)
    {
        if (string.IsNullOrEmpty(text)) return;
        lock (_lock)
        {
            long index = _base + _count;
            var entry = new Entry(time, kind, text);
            if (_count < _ring.Length)
            {
                _ring[(_start + _count) % _ring.Length] = entry;
                _count++;
            }
            else
            {
                _ring[_start] = entry;
                _start = (_start + 1) % _ring.Length;
                _base++;
            }
            if (_sink != null)
            {
                // A failing sink must never cost the line its place in the buffer, or speech itself.
                try { _sink(index.ToString(CultureInfo.InvariantCulture) + " " + KindLabel(kind) + ": " + Flat(text)); }
                catch { }
            }
        }
    }

    /// <summary>
    /// Lines with an index at or above <paramref name="since"/>, one per line as
    /// <c>index HH:mm:ss.fff kind: text</c>. <paramref name="next"/> is the cursor for the
    /// next call. A cursor older than the buffer starts at the oldest line kept; the text then
    /// begins with a line saying how many were lost, so a gap is never silent.
    /// </summary>
    public string Render(long since, out long next)
    {
        lock (_lock)
        {
            long end = _base + _count;
            var sb = new StringBuilder();
            if (since < _base)
            {
                if (since >= 0 && _base > 0)
                    sb.Append("# ").Append(_base - since).Append(" older line(s) evicted\n");
                since = _base;
            }
            for (long i = since; i < end; i++)
            {
                var e = _ring[(int)((_start + (i - _base)) % _ring.Length)];
                sb.Append(i).Append(' ')
                  .Append(e.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ')
                  .Append(KindLabel(e.Kind)).Append(": ")
                  .Append(Flat(e.Text)).Append('\n');
            }
            next = end;
            return sb.ToString();
        }
    }

    private static string Flat(string text) => text.Replace("\r", " ").Replace("\n", " ");

    public static string KindLabel(SpeechKind kind) => kind switch
    {
        SpeechKind.Polite => "say",
        SpeechKind.Interrupt => "INTERRUPT",
        SpeechKind.Queued => "queue",
        SpeechKind.Suppressed => "suppressed",
        SpeechKind.Held => "held",
        SpeechKind.Released => "released",
        SpeechKind.Dropped => "dropped",
        SpeechKind.Key => "key",
        _ => kind.ToString(),
    };
}
