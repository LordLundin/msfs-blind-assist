namespace MSFSBlindAssist.Accessibility;

/// <summary>
/// Keeps a guidance cue clear of every other line while the flare or the rollout is under way (CUE-1). Pure and
/// clock-driven, so its timing is tested without a screen reader; <see cref="ScreenReaderAnnouncer"/> consults it
/// for every line it speaks.
///
/// <para>A cue is a line a guidance owner speaks through <see cref="ScreenReaderAnnouncer.AnnounceCue"/> (visual
/// guidance, the landing assist's flare and rollout, taxi guidance). The window is open while any holder says so
/// (<see cref="AddHolder"/>: visual guidance from its first flare call through touchdown, the landing assist while
/// engaged, exit guidance's landing rollout). While it is open:</para>
/// <list type="bullet">
/// <item>Another line that arrives while a cue is speaking, or while earlier lines are still waiting, waits.</item>
/// <item>A cue that arrives while another line is speaking (or queued in the reader) interrupts it, and that line
/// goes back to the front of the waiting lines, to be spoken again in full: the cue is never delayed, nothing is
/// lost.</item>
/// <item>Waiting lines are spoken one at a time, politely, each once no cue and no other line is speaking.</item>
/// </list>
/// When the window closes the waiting lines are all spoken, in order. With it closed and nothing waiting, every
/// line passes as it came.
///
/// <para>"Speaking" is the reader timeline this class keeps of every line handed over: a polite line starts where
/// the one before it ends, an interrupting one cuts everything before it, and each lasts its spoken length: a cue's
/// measured hold when it has one, else its measured length plus the cue margin; another line's measured length
/// (in the app <see cref="SpokenLength.Seconds"/>: the line measured through System.Speech at Rate 0, as VG-1
/// measures).</para>
/// </summary>
internal sealed class GuidanceCuePriority
{
    private sealed class Entry
    {
        public required string Text;
        public required DateTime At;
        public required bool Interrupt;
        public required bool Cue;
        public double? Seconds;   // measured lazily: only a cue needs it
        public bool InWindow;     // handed over while the window was open
    }

    // A line is kept on the timeline this long after it was handed over; no line speaks that long.
    internal static readonly TimeSpan TimelineKeep = TimeSpan.FromSeconds(60);
    private const int TimelineMax = 64;

    private readonly Func<string, double> spokenSeconds;
    private readonly double cueMargin;
    private readonly List<Func<bool>> holders = new();
    private readonly List<Entry> timeline = new();
    private readonly List<string> waiting = new();
    private readonly object sync = new();

    /// <param name="spokenSeconds">A line's voiced length, as measured (no margin).</param>
    /// <param name="cueMargin">Added to a cue's measured length when its owner gives no hold, as the owners' own
    /// holds add it: other lines wait that much longer. Another line's length takes none, so a line that has
    /// finished is never taken for one a cue cut, and said twice.</param>
    public GuidanceCuePriority(Func<string, double> spokenSeconds, double cueMargin = 1.0)
    {
        this.spokenSeconds = spokenSeconds;
        this.cueMargin = cueMargin;
    }

    /// <summary>Adds a guidance owner: the window is open while any holder returns true. A holder that throws counts
    /// as closed.</summary>
    public void AddHolder(Func<bool> holds)
    {
        lock (sync) holders.Add(holds);
    }

    /// <summary>Whether the window is open now.</summary>
    public bool IsOpen
    {
        get { lock (sync) return OpenLocked(); }
    }

    /// <summary>Lines waiting to be spoken.</summary>
    public int WaitingCount
    {
        get { lock (sync) return waiting.Count; }
    }

    /// <summary>
    /// A cue is being handed over (<paramref name="interrupt"/> as its owner asked; <paramref name="measuredSeconds"/>
    /// its measured hold, 0 for none). Returns whether to hand it over interrupting: true as asked, and also when the
    /// window is open and another line is still speaking or queued, which then goes back to wait.
    /// </summary>
    public bool Cue(string text, bool interrupt, double measuredSeconds, DateTime now)
    {
        lock (sync)
        {
            bool deliverInterrupting = interrupt;
            bool open = OpenLocked();
            // Open: every other line still speaking or queued in the reader. Closed: only the lines handed over in the
            // window, which the window still answers for: the cue that closes it ("Rollout guidance complete", said
            // as its owner lets go) must not cut a line released a moment before and lose it. With neither, nothing
            // is measured: outside a landing a cue costs one list scan.
            if (!open && !timeline.Any(e => e.InWindow && !e.Cue))
            {
                Record(text, now, interrupt, cue: true, measuredSeconds > 0 ? measuredSeconds : null, inWindow: false);
                return interrupt;
            }
            var projection = Project();
            var othersInFlight = projection.Where(p => !p.Entry.Cue && p.End > now && (open || p.Entry.InWindow))
                .Select(p => p.Entry.Text).ToList();
            bool cueInFlight = projection.Any(p => p.Entry.Cue && p.End > now);
            // Cutting a cue still being read would trade one cue for another: only a polite cue queued behind another
            // cue stays polite (a line from before the window opened can then precede it).
            if (othersInFlight.Count > 0 && (interrupt || !cueInFlight))
            {
                deliverInterrupting = true;
                waiting.InsertRange(0, othersInFlight);
            }
            Record(text, now, deliverInterrupting, cue: true, measuredSeconds > 0 ? measuredSeconds : null, open);
            return deliverInterrupting;
        }
    }

    /// <summary>
    /// Another line is being handed over. Returns true to hand it over now, as it came; false when it waits (a cue is
    /// speaking in an open window, or lines are already waiting). Call <see cref="Due"/> first, so lines that are
    /// due go before it.
    /// </summary>
    public bool Other(string text, bool interrupt, DateTime now)
    {
        lock (sync)
        {
            bool open = OpenLocked();
            if (waiting.Count > 0 || (open && CueSpeakingUntil(Project()) > now))
            {
                waiting.Add(text);
                return false;
            }
            Record(text, now, interrupt, cue: false, null, open);
            return true;
        }
    }

    /// <summary>
    /// The waiting lines to hand over now, politely and in order: all of them once the window has closed; while it
    /// is open, the first one, once no cue and no other line is speaking. Each is recorded as handed over. Call it
    /// before another line (so lines due go before it) but AFTER a cue: released lines queue behind the cue, where
    /// an interrupting cue handed over after them would cut them, unprotected once the window has closed.
    /// </summary>
    public IReadOnlyList<string> Due(DateTime now)
    {
        lock (sync)
        {
            if (waiting.Count == 0) return Array.Empty<string>();
            var released = new List<string>();
            bool open = OpenLocked();
            if (!open)
            {
                released.AddRange(waiting);
                waiting.Clear();
            }
            else
            {
                var projection = Project();
                if (projection.Any(p => p.End > now)) return Array.Empty<string>();
                released.Add(waiting[0]);
                waiting.RemoveAt(0);
            }
            foreach (var line in released) Record(line, now, interrupt: false, cue: false, null, open);
            return released;
        }
    }

    /// <summary>When the last cue on the timeline finishes speaking.</summary>
    public DateTime CueSpeakingUntil()
    {
        lock (sync) return CueSpeakingUntil(Project());
    }

    private static DateTime CueSpeakingUntil(List<(Entry Entry, DateTime Start, DateTime End)> projection)
    {
        DateTime until = DateTime.MinValue;
        foreach (var p in projection)
            if (p.Entry.Cue && p.End > until) until = p.End;
        return until;
    }

    private bool OpenLocked()
    {
        foreach (var h in holders)
        {
            try { if (h()) return true; }
            catch { /* a holder that fails is closed: never a reason to hold speech */ }
        }
        return false;
    }

    private void Record(string text, DateTime now, bool interrupt, bool cue, double? seconds, bool inWindow)
    {
        timeline.Add(new Entry { Text = text, At = now, Interrupt = interrupt, Cue = cue, Seconds = seconds, InWindow = inWindow });
        while (timeline.Count > TimelineMax || (timeline.Count > 0 && now - timeline[0].At > TimelineKeep))
            timeline.RemoveAt(0);
    }

    /// <summary>
    /// The reader timeline: when each line handed over starts and stops. A polite line starts where everything before
    /// it ends; an interrupting one starts at once and cuts every line still speaking or queued.
    /// </summary>
    private List<(Entry Entry, DateTime Start, DateTime End)> Project()
    {
        var result = new List<(Entry Entry, DateTime Start, DateTime End)>(timeline.Count);
        DateTime busyUntil = DateTime.MinValue;
        foreach (var e in timeline)
        {
            DateTime start;
            if (e.Interrupt)
            {
                for (int i = 0; i < result.Count; i++)
                {
                    var p = result[i];
                    if (p.End > e.At) result[i] = (p.Entry, p.Start < e.At ? p.Start : e.At, e.At);
                }
                start = e.At;
            }
            else start = busyUntil > e.At ? busyUntil : e.At;

            e.Seconds ??= SafeSeconds(e.Text) * (e.Cue ? cueMargin : 1.0);
            DateTime end = start.AddSeconds(e.Seconds.Value);
            result.Add((e, start, end));
            busyUntil = end;
        }
        return result;
    }

    private double SafeSeconds(string text)
    {
        try { return Math.Max(0, spokenSeconds(text)); }
        catch { return SpokenLength.FallbackSeconds(text); }
    }
}
