using MSFSBlindAssist.Accessibility;
using Xunit;
using Xunit.Abstractions;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// CUE-1: while the flare/rollout window is open, no other line plays over a guidance cue or delays it; other lines
/// wait until the cue has spoken and are then spoken, nothing lost. Pure timing of <see cref="GuidanceCuePriority"/>,
/// plus the 2026-12-07 C680 landing at ESIB 19 replayed through it (<see cref="CueTimeline"/>).
/// </summary>
public class GuidanceCuePriorityTests
{
    private readonly ITestOutputHelper output;
    public GuidanceCuePriorityTests(ITestOutputHelper output) => this.output = output;

    private static readonly DateTime T0 = new(2026, 12, 7, 12, 45, 0, DateTimeKind.Utc);
    private static DateTime At(double s) => T0.AddSeconds(s);

    // Every line one second long unless a cue brings its measured hold.
    private static GuidanceCuePriority Gate(bool open = true) => Gate(() => open);
    private static GuidanceCuePriority Gate(Func<bool> open)
    {
        var g = new GuidanceCuePriority(_ => 1.0);
        g.AddHolder(open);
        return g;
    }

    [Fact]
    public void With_the_window_closed_every_line_passes_as_it_came()
    {
        var g = Gate(open: false);
        Assert.False(g.Cue("Flare", interrupt: false, 0.6, At(0)));
        Assert.True(g.Other("RETARD", interrupt: false, At(0.1)));
        Assert.True(g.Other("Heading 180", interrupt: true, At(0.2)));
        Assert.True(g.Cue("1 right", interrupt: true, 0, At(0.3)));
        Assert.Equal(0, g.WaitingCount);
    }

    [Fact]
    public void Another_line_waits_while_a_cue_speaks_and_is_spoken_politely_after_it()
    {
        var g = Gate();
        Assert.False(g.Cue("Flare", interrupt: false, 0.6, At(0)));
        Assert.False(g.Other("RETARD", interrupt: true, At(0.3)));   // even an interrupting one
        Assert.Empty(g.Due(At(0.5)));
        Assert.Equal(new[] { "RETARD" }, g.Due(At(0.61)));
        Assert.Equal(0, g.WaitingCount);
    }

    [Fact]
    public void A_cue_never_waits_behind_another_line_it_cuts_it_and_the_line_is_said_again_after()
    {
        var g = Gate();
        Assert.True(g.Other("Autothrottle: Disconnected", interrupt: false, At(0)));   // 1 s, to 1.0
        Assert.True(g.Cue("Touchdown", interrupt: false, 0.9, At(0.5)));                 // polite asked, cuts it
        Assert.Equal(1, g.WaitingCount);
        Assert.Empty(g.Due(At(1.3)));
        Assert.Equal(new[] { "Autothrottle: Disconnected" }, g.Due(At(1.41)));
    }

    [Fact]
    public void Every_line_queued_in_the_reader_behind_the_one_speaking_goes_back_in_order()
    {
        var open = false;
        var g = Gate(() => open);
        Assert.True(g.Other("A", false, At(0)));     // 0 to 1
        Assert.True(g.Other("B", false, At(0.1)));   // queued: 1 to 2
        Assert.True(g.Other("C", false, At(0.2)));   // queued: 2 to 3
        open = true;
        Assert.True(g.Cue("Flare", false, 0.6, At(1.5)));   // A has finished; B speaks, C waits in the reader
        Assert.Equal(new[] { "B" }, g.Due(At(2.11)));
        Assert.Empty(g.Due(At(2.5)));                  // B speaks again until 3.1
        Assert.Equal(new[] { "C" }, g.Due(At(3.12)));
    }

    [Fact]
    public void Lines_waiting_keep_their_order_and_a_new_line_goes_behind_them()
    {
        var g = Gate();
        g.Cue("Prepare to flare", false, 1.3, At(0));
        Assert.False(g.Other("one", false, At(0.1)));
        Assert.False(g.Other("two", false, At(0.2)));
        Assert.Equal(new[] { "one" }, g.Due(At(1.31)));
        Assert.False(g.Other("three", false, At(1.4)));   // "one" speaks; "two" still waits
        Assert.Equal(new[] { "two" }, g.Due(At(2.31)));
        Assert.Equal(new[] { "three" }, g.Due(At(3.32)));
    }

    [Fact]
    public void A_polite_cue_behind_another_cue_stays_polite()
    {
        var open = false;
        var g = Gate(() => open);
        g.Cue("Visual guidance off", false, 0, At(0));   // 0 to 1
        g.Other("On ground", false, At(0.01));            // window still closed: queued behind it, 1 to 2
        open = true;
        Assert.False(g.Cue("Rollout guidance", false, 0, At(0.02)));   // never cuts "Visual guidance off"
    }

    [Fact]
    public void When_the_window_closes_every_waiting_line_is_spoken_in_order()
    {
        var open = true;
        var g = Gate(() => open);
        g.Cue("Rollout guidance", false, 0, At(0));
        g.Other("75 knots.", false, At(0.1));
        g.Other("Advisory: NO TAKEOFF", false, At(0.2));
        open = false;
        Assert.Equal(new[] { "75 knots.", "Advisory: NO TAKEOFF" }, g.Due(At(0.3)));
    }

    // "Rollout guidance complete" is said as the landing assist lets go of the window, interrupting: a line released
    // in the window a moment before goes back to wait, and comes out after it.
    [Fact]
    public void The_cue_that_closes_the_window_does_not_lose_a_line_released_in_it()
    {
        var open = true;
        var g = Gate(() => open);
        g.Cue("Rollout guidance", false, 0, At(0));
        g.Other("Advisory: NO TAKEOFF", false, At(0.1));
        Assert.Equal(new[] { "Advisory: NO TAKEOFF" }, g.Due(At(1.01)));   // speaks to 2.01
        open = false;
        Assert.True(g.Cue("Rollout guidance complete", interrupt: true, 0, At(1.5)));
        Assert.Equal(new[] { "Advisory: NO TAKEOFF" }, g.Due(At(1.5)));   // politely, behind the cue
    }

    [Fact]
    public void Outside_the_window_nothing_is_measured()
    {
        int measured = 0;
        var g = new GuidanceCuePriority(_ => { measured++; return 1.0; });
        g.AddHolder(() => false);
        g.Other("Gear down", false, At(0));
        g.Cue("Taxiway B, left turn", true, 0, At(0.5));
        g.Cue("In 300 feet, turn left", false, 0, At(0.7));
        Assert.Empty(g.Due(At(1)));
        Assert.Equal(0, measured);
    }

    [Fact]
    public void A_holder_that_throws_keeps_the_window_closed()
    {
        var g = new GuidanceCuePriority(_ => 1.0);
        g.AddHolder(() => throw new InvalidOperationException());
        Assert.False(g.IsOpen);
        g.Cue("Flare", false, 0.6, At(0));
        Assert.True(g.Other("RETARD", false, At(0.1)));
    }

    [Fact]
    public void A_cues_measured_hold_wins_over_the_measured_length()
    {
        var g = new GuidanceCuePriority(_ => 5.0);
        g.AddHolder(() => true);
        g.Cue("Flare", false, 0.6, At(0));
        Assert.Equal(At(0.6), g.CueSpeakingUntil());
        g.Cue("1 right", true, 0, At(1));
        Assert.Equal(At(6), g.CueSpeakingUntil());
    }

    [Fact]
    public void Trailing_silence_is_not_speaking_time()
    {
        // 16 kHz: 0.25 s of voice then 0.5 s of near-silence.
        var pcm = new byte[(int)(0.75 * 16000) * 2];
        for (int i = 0; i < 4000; i++) BitConverter.GetBytes((short)(i % 2 == 0 ? 8000 : -8000)).CopyTo(pcm, i * 2);
        for (int i = 4000; i < 12000; i++) BitConverter.GetBytes((short)50).CopyTo(pcm, i * 2);
        Assert.Equal(0.25, SpokenLength.VoicedSeconds(pcm, 16000), 3);
        Assert.Equal(0, SpokenLength.VoicedSeconds(new byte[64], 16000));
    }

    [Fact]
    public void AnnounceCue_reaches_the_test_doubles_as_Announce_or_AnnounceImmediate()
    {
        var speech = new SpeechCapture();
        speech.AnnounceCue("Flare", interrupt: false, 0.6);
        speech.AnnounceCue("1 right", interrupt: true);
        Assert.Equal(new[] { ("Flare", false), ("1 right", true) },
            speech.Spoken.Select(s => (s.Text, s.Interrupted)));
    }

    // ---- The 2026-12-07 landing (C680, ESIB 19) ------------------------------------------------------------------

    // Each line's voiced length: measured 2026-12-07 through System.Speech at Rate 0 into a stream, trailing silence
    // trimmed (SpokenLength's own measurement). The reader speaks each line this long; the gate holds other lines
    // behind visual guidance's own lines for their HOLD_ constants, and behind every other cue for this plus a fifth.
    private static readonly Dictionary<string, double> Measured = new()
    {
        ["Prepare to flare"] = 1.02, ["Flare"] = 0.60, ["Touchdown"] = 0.78,
        ["1 right"] = 0.73, ["2 right"] = 0.68, ["1 left"] = 0.75, ["matched"] = 0.68,
        ["RETARD"] = 0.60, ["Autothrottle: Disconnected"] = 1.95, ["RETARD off"] = 0.83,
        ["Glideslope lost"] = 1.24, ["PIT, ALTS armed"] = 1.48, ["Visual guidance off"] = 1.24,
        ["On ground"] = 0.75, ["Rollout guidance"] = 1.15, ["75 knots."] = 1.47,
        ["Advisory: NO TAKEOFF"] = 2.01, ["Caution: FUEL LEVEL LOW R"] = 2.20,
        ["Advisory: A/I ENGINE COLD L-R"] = 3.07, ["Advisory: ANTI-ICE ON ENG/STAB"] = 2.90,
        ["Advisory: APU BLD VALVE CLOSED"] = 3.11, ["Master caution"] = 1.16, ["Rollout guidance complete"] = 1.58,
    };
    private static double Length(string text) => Measured[text];

    // Seconds after 12:45:00. Visual guidance's lines and times from its flight recording (visual_guidance_flight.log,
    // VGREC say), the landing assist's from landing_assist.log, the others from the dev server's /speech 2201-2228 as
    // logged in C680-BUGS.md (to 0.1 s), every one of them polite (Announce). "Rollout guidance complete" is not in
    // that list: landing_assist.log ends the rollout below 40 kt at 49.697 with no taxi guidance, where it interrupts.
    private static readonly CueTimeline.Line[] Landing20261207 =
    {
        new(25.844, "1 right", Cue: true, Interrupt: true),
        new(27.268, "2 right", Cue: true, Interrupt: true),
        new(28.167, "Prepare to flare", Cue: true, Interrupt: false, Hold: 1.3),
        new(29.485, "1 right", Cue: true, Interrupt: true),
        new(30.128, "Flare", Cue: true, Interrupt: false, Hold: 0.6),
        new(30.4, "RETARD", Cue: false, Interrupt: false),
        new(32.0, "Autothrottle: Disconnected", Cue: false, Interrupt: false),
        new(32.1, "RETARD off", Cue: false, Interrupt: false),
        new(34.254, "Touchdown", Cue: true, Interrupt: false, Hold: 0.9),
        new(35.156, "2 right", Cue: true, Interrupt: true),
        new(36.1, "Glideslope lost", Cue: false, Interrupt: false),
        new(36.8, "PIT, ALTS armed", Cue: false, Interrupt: false),
        new(38.209, "1 right", Cue: true, Interrupt: true),
        new(38.838, "matched", Cue: true, Interrupt: true),
        new(41.351, "1 left", Cue: true, Interrupt: true),
        new(43.175, "Touchdown", Cue: true, Interrupt: false, Hold: 0.9),
        new(44.023, "Visual guidance off", Cue: true, Interrupt: false),
        new(44.0235, "On ground", Cue: false, Interrupt: false),
        new(44.024, "Rollout guidance", Cue: true, Interrupt: false),
        new(46.0, "75 knots.", Cue: false, Interrupt: false),
        new(46.2, "Advisory: NO TAKEOFF", Cue: false, Interrupt: false),
        new(49.697, "Rollout guidance complete", Cue: true, Interrupt: true),
        new(50.3, "Caution: FUEL LEVEL LOW R", Cue: false, Interrupt: false),
        new(50.3, "Advisory: A/I ENGINE COLD L-R", Cue: false, Interrupt: false),
        new(50.3, "Advisory: ANTI-ICE ON ENG/STAB", Cue: false, Interrupt: false),
        new(50.3, "Advisory: APU BLD VALVE CLOSED", Cue: false, Interrupt: false),
        new(51.0, "Master caution", Cue: false, Interrupt: false),
    };

    // Visual guidance holds the window from "Prepare to flare" (flarePrepareCalled is set before it is said) until it
    // switches off at 44.023; the landing assist from its rollout at 43.380 until the rollout ends at 49.697.
    private static bool WindowOpen20261207(double t) => (t >= 28.167 && t < 44.023) || (t >= 43.380 && t < 49.697);

    [Fact]
    public void The_2026_12_07_landing_before_another_line_delayed_or_cut_a_cue_and_bank_callouts_cut_lines()
    {
        var spoken = CueTimeline.Run(Landing20261207, WindowOpen20261207, Length, gate: false);
        CueTimeline.Print(output, spoken);
        var r = CueTimeline.Judge(spoken, Landing20261207, WindowOpen20261207);
        // Pins the before: "Touchdown" (34.254) waited behind "RETARD off", "Rollout guidance" behind "On ground",
        // and "PIT, ALTS armed" was cut by "1 right" and never heard in full.
        Assert.Contains(r.DelayedCues, d => d.Text == "Touchdown" && d.DelayS > 0.4);
        Assert.Contains(r.DelayedCues, d => d.Text == "Rollout guidance" && d.DelayS > 0.7);
        Assert.Contains("PIT, ALTS armed", r.NeverHeardInFull);
    }

    [Fact]
    public void The_2026_12_07_landing_no_other_line_plays_over_or_delays_a_cue_and_nothing_is_lost()
    {
        var spoken = CueTimeline.Run(Landing20261207, WindowOpen20261207, Length, gate: true);
        CueTimeline.Print(output, spoken);
        var r = CueTimeline.Judge(spoken, Landing20261207, WindowOpen20261207);
        Assert.Empty(r.DelayedCues);
        Assert.Empty(r.CuesCutByOthers);
        Assert.Empty(r.NeverHeardInFull);
    }
}

/// <summary>
/// A scripted sequence of lines fed through <see cref="GuidanceCuePriority"/> exactly as
/// <see cref="ScreenReaderAnnouncer"/> feeds it (a cue, then the lines due behind it; the lines due, then another line;
/// the release timer every 100 ms), and a model of the screen reader they reach: a polite line starts when the one
/// before it ends, an interrupting one cuts everything still speaking or queued.
/// </summary>
internal static class CueTimeline
{
    public sealed record Line(double T, string Text, bool Cue, bool Interrupt, double Hold = 0);
    public sealed record Spoken(string Text, bool Cue, double HandedAt, double Start, double End, bool Cut);
    public sealed record Report(List<(string Text, double DelayS)> DelayedCues, List<string> CuesCutByOthers,
        List<string> NeverHeardInFull);

    private static readonly DateTime T0 = new(2026, 12, 7, 12, 45, 0, DateTimeKind.Utc);

    public static List<Spoken> Run(IEnumerable<Line> lines, Func<double, bool> open, Func<string, double> length, bool gate)
    {
        double now = 0;
        var g = new GuidanceCuePriority(length, SpokenLength.Margin);
        g.AddHolder(() => open(now));
        var handed = new List<(string Text, bool Cue, bool Interrupt, double At, double Seconds)>();
        double Seconds(string text, bool cue) => length(text);
        void Release(double t)
        {
            foreach (var l in g.Due(T0.AddSeconds(t))) handed.Add((l, false, false, t, length(l)));
        }

        var ordered = lines.OrderBy(l => l.T).ToList();
        double end = ordered[^1].T + 20;
        int next = 0;
        for (int tick = (int)Math.Floor(ordered[0].T * 10); tick <= end * 10; tick++)
        {
            double tickT = tick / 10.0;
            while (next < ordered.Count && ordered[next].T < tickT + 0.1)
            {
                var l = ordered[next++];
                now = l.T;
                if (!gate) { handed.Add((l.Text, l.Cue, l.Interrupt, l.T, Seconds(l.Text, l.Cue))); continue; }
                if (l.Cue)
                {
                    handed.Add((l.Text, true, g.Cue(l.Text, l.Interrupt, l.Hold, T0.AddSeconds(l.T)), l.T, Seconds(l.Text, true)));
                    Release(l.T);
                }
                else
                {
                    Release(l.T);
                    if (g.Other(l.Text, l.Interrupt, T0.AddSeconds(l.T)))
                        handed.Add((l.Text, false, l.Interrupt, l.T, length(l.Text)));
                }
            }
            now = tickT + 0.1;
            if (gate) Release(now);
        }

        // The reader.
        var spoken = new List<Spoken>();
        double busy = double.MinValue;
        foreach (var h in handed)
        {
            double start;
            if (h.Interrupt)
            {
                for (int i = 0; i < spoken.Count; i++)
                    if (spoken[i].End > h.At)
                        spoken[i] = spoken[i] with { End = Math.Max(spoken[i].Start, h.At), Cut = true };
                start = h.At;
            }
            else start = Math.Max(busy, h.At);
            spoken.Add(new Spoken(h.Text, h.Cue, h.At, start, start + h.Seconds, Cut: false));
            busy = start + h.Seconds;
        }
        return spoken;
    }

    public static Report Judge(List<Spoken> spoken, IEnumerable<Line> script, Func<double, bool> open)
    {
        // A cue is delayed when it starts later than the cues alone would have it start: on hand-over, or for a polite
        // one where the cue before it ends (a polite cue behind another cue is its owner's own order).
        var delayed = new List<(string Text, double DelayS)>();
        for (int i = 0; i < spoken.Count; i++)
        {
            var s = spoken[i];
            if (!s.Cue || !open(s.HandedAt)) continue;
            double due = s.HandedAt;
            for (int j = 0; j < i; j++)
                if (spoken[j].Cue && spoken[j].End > due) due = spoken[j].End;
            if (s.Start > due + 1e-6) delayed.Add((s.Text, Math.Round(s.Start - due, 2)));
        }
        // A cue cut by another source's line (cut before its end, the cutting line not a cue).
        var cutByOthers = new List<string>();
        foreach (var s in spoken.Where(s => s.Cue && s.Cut && open(s.HandedAt)))
            if (spoken.Any(o => !o.Cue && Math.Abs(o.Start - s.End) < 1e-6 && o.HandedAt >= s.HandedAt))
                cutByOthers.Add(s.Text);
        var heardInFull = spoken.Where(s => !s.Cut && s.End > s.Start).Select(s => s.Text).ToHashSet();
        var lost = script.Where(l => !l.Cue && !heardInFull.Contains(l.Text)).Select(l => l.Text).Distinct().ToList();
        return new Report(delayed, cutByOthers, lost);
    }

    public static void Print(ITestOutputHelper output, List<Spoken> spoken)
    {
        foreach (var s in spoken)
            output.WriteLine(FormattableString.Invariant(
                $"handed {s.HandedAt,7:0.000}  speaks {s.Start,7:0.000}-{s.End,7:0.000}  {(s.Cue ? "CUE  " : "other")} {(s.Cut ? "cut " : "    ")} {s.Text}"));
    }
}
