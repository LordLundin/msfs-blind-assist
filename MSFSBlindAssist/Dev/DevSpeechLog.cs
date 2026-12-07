using System.Globalization;
using System.Text;
using MSFSBlindAssist.Accessibility;

namespace MSFSBlindAssist.Dev;

/// <summary>
/// Thread-safe ring buffer of the lines the app handed to its announcer, so the developer
/// driver (which cannot hear the screen reader) can read back what was said. Every line has
/// a stable, ever-increasing index; a reader passes the cursor it was last given and gets
/// only what is new, even after older lines have been evicted.
/// </summary>
internal sealed class DevSpeechLog
{
    public const int DefaultCapacity = 1000;

    private readonly record struct Entry(DateTime Time, SpeechKind Kind, string Text);

    private readonly object _lock = new();
    private readonly List<Entry> _lines = new();
    private readonly int _capacity;
    private long _base; // global index of _lines[0]

    public DevSpeechLog(int capacity = DefaultCapacity) => _capacity = Math.Max(1, capacity);

    /// <summary>The index the next line will receive; pass it as <c>since</c> to wait for new lines only.</summary>
    public long Next
    {
        get { lock (_lock) return _base + _lines.Count; }
    }

    public void Add(SpeechKind kind, string text, DateTime time)
    {
        if (string.IsNullOrEmpty(text)) return;
        lock (_lock)
        {
            _lines.Add(new Entry(time, kind, text));
            if (_lines.Count > _capacity)
            {
                _lines.RemoveAt(0);
                _base++;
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
            long end = _base + _lines.Count;
            var sb = new StringBuilder();
            if (since < _base)
            {
                if (since >= 0 && _base > 0)
                    sb.Append("# ").Append(_base - since).Append(" older line(s) evicted\n");
                since = _base;
            }
            for (long i = since; i < end; i++)
            {
                var e = _lines[(int)(i - _base)];
                sb.Append(i).Append(' ')
                  .Append(e.Time.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture)).Append(' ')
                  .Append(KindLabel(e.Kind)).Append(": ")
                  .Append(e.Text.Replace("\r", " ").Replace("\n", " ")).Append('\n');
            }
            next = end;
            return sb.ToString();
        }
    }

    public static string KindLabel(SpeechKind kind) => kind switch
    {
        SpeechKind.Polite => "say",
        SpeechKind.Interrupt => "INTERRUPT",
        SpeechKind.Queued => "queue",
        SpeechKind.Suppressed => "suppressed",
        SpeechKind.Held => "held",
        SpeechKind.Released => "released",
        SpeechKind.Dropped => "dropped",
        _ => kind.ToString(),
    };
}
