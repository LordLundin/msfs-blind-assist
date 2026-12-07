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
/// line passes as it came. Before any waiting line is spoken, those its source marked out of date are dropped
/// (<see cref="HeldLine"/>, CUE-2): a state line replaced by a newer one, a passing reading, a message no longer
/// shown; lines that each say part of a state become the one line their source recomposes.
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
        public HeldLine? Held;    // its source's word on what becomes of it when held (CUE-2)
    }

    // Recompose: for a line kept for its key (CUE-2), the oldest merged line's HeldLine.Recompose.
    private sealed record Waiting(string Text, HeldLine? Held, bool Requeued, Func<string?>? Recompose = null)
    {
        // A recomposing line (a HeldLine.Recompose under a key) a cue never cut.
        public bool Recomposes => !Requeued && Held is { Supersedes: not null, Recompose: not null };
    }

    // A line is kept on the timeline this long after it was handed over; no line speaks that long.
    internal static readonly TimeSpan TimelineKeep = TimeSpan.FromSeconds(60);
    private const int TimelineMax = 64;

    private readonly Func<string, double> spokenSeconds;
    private readonly double cueMargin;
    private readonly List<Func<bool>> holders = new();
    private readonly List<Entry> timeline = new();
    private readonly List<Waiting> waiting = new();
    // The last line handed over under each supersede key (CUE-2): a held line saying the same again is dropped.
    private readonly Dictionary<string, string> lastSaid = new(StringComparer.Ordinal);
    private readonly object sync = new();

    /// <summary>Told each held line dropped unspoken (CUE-2), under the gate's lock: report it, nothing more.</summary>
    public Action<string>? Dropped { get; set; }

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
    /// window is open and another line is still speaking or queued, which then goes back to wait. With the window
    /// closed, false while a line released in it still speaks, so that line is never cut and said twice.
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
            if (!open)
            {
                // The cue that closes the window goes politely behind a line released in it that is still speaking:
                // cut, that line would be said twice (CUE-2). The window is closed, so the cue is owed no clear air.
                if (projection.Any(p => !p.Entry.Cue && p.Entry.InWindow && p.End > now)) deliverInterrupting = false;
                Record(text, now, deliverInterrupting, cue: true, measuredSeconds > 0 ? measuredSeconds : null, inWindow: false);
                return deliverInterrupting;
            }
            var othersInFlight = projection.Where(p => !p.Entry.Cue && p.End > now).Select(p => p.Entry).ToList();
            bool cueInFlight = projection.Any(p => p.Entry.Cue && p.End > now);
            // Cutting a cue still being read would trade one cue for another: only a polite cue queued behind another
            // cue stays polite (a line from before the window opened can then precede it).
            if (othersInFlight.Count > 0 && (interrupt || !cueInFlight))
            {
                deliverInterrupting = true;
                var again = new List<Waiting>();
                foreach (var e in othersInFlight)
                {
                    if (e.Held?.DropWhenHeld == true) Dropped?.Invoke(e.Text);
                    else again.Add(new Waiting(e.Text, e.Held, Requeued: true));
                }
                waiting.InsertRange(0, again);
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
    public bool Other(string text, bool interrupt, DateTime now, HeldLine? held = null)
    {
        lock (sync)
        {
            bool open = OpenLocked();
            // Open: any line still speaking or queued holds it, not only a cue, so the reader holds at most one other
            // line at a time: a cue cuts at most that one, and the cue that closes the window waits at most for it.
            if (waiting.Count > 0 || (open && Project().Any(p => p.End > now)))
            {
                if (held?.DropWhenHeld == true) Dropped?.Invoke(text);
                else waiting.Add(new Waiting(text, held, Requeued: false));
                return false;
            }
            Record(text, now, interrupt, cue: false, null, open, held);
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
            var released = new List<Waiting>();
            bool open = OpenLocked();
            if (open && Project().Any(p => p.End > now)) return Array.Empty<string>();
            Prune();
            if (!open)
            {
                released.AddRange(waiting);
                waiting.Clear();
            }
            else if (waiting.Count > 0)
            {
                released.Add(waiting[0]);
                waiting.RemoveAt(0);
            }
            var said = new List<string>(released.Count);
            foreach (var line in released)
            {
                string? text = line.Text;
                if (line.Recomposes)
                {
                    text = SafeRecompose(line.Recompose ?? line.Held!.Recompose!, line.Text);
                    if (string.IsNullOrEmpty(text)) { Dropped?.Invoke(line.Text); continue; }
                }
                Record(text, now, interrupt: false, cue: false, null, open, line.Held);
                said.Add(text);
            }
            return said;
        }
    }

    private static string? SafeRecompose(Func<string?> recompose, string asCame)
    {
        try { return recompose(); }
        catch { return asCame; }
    }

    /// <summary>
    /// Drops the waiting lines their sources say are out of date (CUE-2): one a later waiting line with the same
    /// supersede key replaces; one saying what was last said under its key (unless a cue cut it, so it was never
    /// heard in full); one whose check says it no longer holds. Lines with no <see cref="HeldLine"/> all stay.
    /// Recomposing lines (<see cref="HeldLine.Recompose"/>) under one key merge into the newest, which carries the
    /// oldest's Recompose to its release; one a cue cut stays as it was.
    /// </summary>
    private void Prune()
    {
        var newer = new HashSet<string>(StringComparer.Ordinal);
        var keptFor = new Dictionary<string, int>(StringComparer.Ordinal);
        var drop = new bool[waiting.Count];
        var items = waiting.ToArray();
        for (int i = items.Length - 1; i >= 0; i--)
        {
            var w = items[i];
            if (w.Recomposes)
            {
                string group = w.Held!.Supersedes!;
                if (keptFor.TryGetValue(group, out int k))
                {
                    drop[i] = true;
                    items[k] = items[k] with { Recompose = w.Recompose ?? w.Held.Recompose };   // the oldest's, last
                }
                else keptFor[group] = i;
            }
            else if (w.Held?.Supersedes is { } key && !(w.Requeued && w.Held.Recompose != null))
                drop[i] = !newer.Add(key)
                    || (!w.Requeued && lastSaid.TryGetValue(key, out var said) && said == w.Text);
            if (!drop[i] && w.Held?.StillTrue is { } stillTrue) drop[i] = !SafeStillTrue(stillTrue);
        }
        var kept = new List<Waiting>(items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            if (drop[i]) Dropped?.Invoke(items[i].Text);
            else kept.Add(items[i]);
        }
        waiting.Clear();
        waiting.AddRange(kept);
    }

    private static bool SafeStillTrue(Func<bool> stillTrue)
    {
        try { return stillTrue(); }
        catch { return true; }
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

    private void Record(string text, DateTime now, bool interrupt, bool cue, double? seconds, bool inWindow,
        HeldLine? held = null)
    {
        if (held?.Supersedes is { } key) lastSaid[key] = text;
        timeline.Add(new Entry { Text = text, At = now, Interrupt = interrupt, Cue = cue, Seconds = seconds, InWindow = inWindow, Held = held });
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
