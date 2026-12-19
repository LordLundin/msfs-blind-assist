using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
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
    // in the window a moment before and still speaking is neither cut nor said twice (CUE-2): the cue goes politely
    // behind it.
    [Fact]
    public void The_cue_that_closes_the_window_goes_behind_a_line_released_in_it_never_cutting_or_repeating_it()
    {
        var open = true;
        var g = Gate(() => open);
        g.Cue("Rollout guidance", false, 0, At(0));
        g.Other("Advisory: NO TAKEOFF", false, At(0.1));
        Assert.Equal(new[] { "Advisory: NO TAKEOFF" }, g.Due(At(1.01)));   // speaks to 2.01
        open = false;
        Assert.False(g.Cue("Rollout guidance complete", interrupt: true, 0, At(1.5)));
        Assert.Empty(g.Due(At(1.5)));
        // Once it has finished, the closing cue interrupts as its owner asked.
        Assert.True(g.Cue("Rollout guidance complete", interrupt: true, 0, At(2.1)));
    }

    // ---- CUE-2: held lines out of date by their source's word are dropped ---------------------------------------

    [Fact]
    public void Held_lines_with_one_supersede_key_keep_only_the_newest_in_its_place()
    {
        var dropped = new List<string>();
        var g = Gate();
        g.Dropped = dropped.Add;
        var ground = HeldLine.ForVariable("SIM_ON_GROUND");
        g.Cue("Rollout guidance", false, 5, At(0));
        Assert.False(g.Other("Airborne", false, At(0.1), ground));
        Assert.False(g.Other("Gear lever: Up", false, At(0.2)));   // no HeldLine: always said
        Assert.False(g.Other("On ground", false, At(0.3), ground));
        Assert.Equal(new[] { "Gear lever: Up" }, g.Due(At(5.01)));
        Assert.Equal(new[] { "On ground" }, g.Due(At(6.02)));
        Assert.Equal(new[] { "Airborne" }, dropped);
    }

    [Fact]
    public void A_held_state_line_saying_what_was_last_said_under_its_key_is_dropped()
    {
        var dropped = new List<string>();
        var g = Gate();
        g.Dropped = dropped.Add;
        var gs = HeldLine.ForVariable("MON_GlideSlopeAlive");
        Assert.True(g.Other("Glideslope lost", false, At(0), gs));
        g.Cue("Flare", false, 3, At(1.1));
        g.Other("Glideslope alive", false, At(1.2), gs);
        g.Other("Glideslope lost", false, At(1.3), gs);
        Assert.Empty(g.Due(At(4.2)));
        Assert.Equal(0, g.WaitingCount);
        Assert.Equal(new[] { "Glideslope alive", "Glideslope lost" }, dropped);
    }

    [Fact]
    public void A_passing_reading_is_dropped_when_held_and_said_when_not()
    {
        var dropped = new List<string>();
        var g = Gate();
        g.Dropped = dropped.Add;
        Assert.True(g.Other("95 knots.", false, At(0), HeldLine.Passing));
        g.Cue("Rollout guidance", false, 2, At(1.1));
        Assert.False(g.Other("80 knots.", false, At(1.5), HeldLine.Passing));
        Assert.Equal(0, g.WaitingCount);
        Assert.Equal(new[] { "80 knots." }, dropped);
    }

    [Fact]
    public void A_passing_reading_a_cue_cuts_is_dropped_not_said_again()
    {
        var dropped = new List<string>();
        var g = Gate();
        g.Dropped = dropped.Add;
        Assert.True(g.Other("80 knots.", false, At(0), HeldLine.Passing));
        Assert.True(g.Cue("1 right", interrupt: true, 0, At(0.5)));
        Assert.Equal(0, g.WaitingCount);
        Assert.Equal(new[] { "80 knots." }, dropped);
    }

    [Fact]
    public void A_held_message_is_said_only_while_its_check_still_holds()
    {
        var dropped = new List<string>();
        var open = true;
        var g = Gate(() => open);
        g.Dropped = dropped.Add;
        bool noTakeoffShown = true;
        g.Cue("Rollout guidance", false, 5, At(0));
        g.Other("Advisory: NO TAKEOFF", false, At(0.1), new HeldLine { StillTrue = () => noTakeoffShown });
        g.Other("Advisory: APU BLD VALVE CLOSED", false, At(0.2), new HeldLine { StillTrue = () => true });
        g.Other("Caution: CHECK", false, At(0.3), new HeldLine { StillTrue = () => throw new InvalidOperationException() });
        noTakeoffShown = false;
        open = false;
        Assert.Equal(new[] { "Advisory: APU BLD VALVE CLOSED", "Caution: CHECK" }, g.Due(At(0.4)));
        Assert.Equal(new[] { "Advisory: NO TAKEOFF" }, dropped);
    }

    [Fact]
    public void A_state_line_a_cue_cut_is_said_again_though_it_was_the_last_said()
    {
        var g = Gate();
        var fma = HeldLine.Replaces("fma");
        Assert.True(g.Other("PIT, ALTS armed", false, At(0), fma));
        Assert.True(g.Cue("1 right", interrupt: true, 0, At(0.5)));
        Assert.Equal(new[] { "PIT, ALTS armed" }, g.Due(At(1.71)));
    }

    // ---- Recomposed lines (CUE-2): lines that each say part of a state become one line at release

    // A source whose lines each say only the parts of its state that changed, as the C680 FMA does.
    private sealed class PartSource
    {
        public Dictionary<string, string> State = new();
        public HeldLine Line(Dictionary<string, string> heard) => HeldLine.Recomposed("parts", () =>
        {
            var parts = State.Where(kv => !heard.TryGetValue(kv.Key, out var v) || v != kv.Value).Select(kv => kv.Value).ToList();
            return parts.Count == 0 ? null : string.Join(", ", parts);
        });
    }

    [Fact]
    public void Held_lines_that_each_say_part_of_a_state_become_the_one_line_the_oldest_recomposes()
    {
        var open = true;
        var dropped = new List<string>();
        var g = Gate(() => open);
        g.Dropped = dropped.Add;
        var src = new PartSource { State = new() { ["at"] = "SPD", ["vert"] = "GS" } };
        var heard = new Dictionary<string, string>(src.State);
        g.Cue("Flare", false, 5, At(0));
        src.State["at"] = "RETARD";
        Assert.False(g.Other("RETARD", false, At(0.1), src.Line(new(heard))));
        var afterRetard = new Dictionary<string, string>(src.State);
        src.State["vert"] = "PIT";
        Assert.False(g.Other("PIT", false, At(0.2), src.Line(afterRetard)));
        Assert.Empty(g.Due(At(1)));
        open = false;
        Assert.Equal(new[] { "RETARD, PIT" }, g.Due(At(1.1)));   // the later line never drops the other slot's
        Assert.Equal(new[] { "RETARD" }, dropped);                 // merged into the one line
    }

    [Fact]
    public void Recomposed_held_lines_whose_state_came_back_say_nothing()
    {
        var open = true;
        var dropped = new List<string>();
        var g = Gate(() => open);
        g.Dropped = dropped.Add;
        var src = new PartSource { State = new() { ["at"] = "SPD" } };
        g.Cue("Flare", false, 5, At(0));
        src.State["at"] = "RETARD";
        g.Other("RETARD", false, At(0.1), src.Line(new() { ["at"] = "SPD" }));
        src.State["at"] = "SPD";
        g.Other("SPD", false, At(0.2), src.Line(new() { ["at"] = "RETARD" }));
        open = false;
        Assert.Empty(g.Due(At(1)));
        Assert.Equal(new[] { "RETARD", "SPD" }, dropped);
    }

    [Fact]
    public void A_recomposed_line_a_cue_cut_is_said_again_as_it_was_and_the_next_says_what_changed_after_it()
    {
        var open = true;
        var g = Gate(() => open);
        var src = new PartSource { State = new() { ["at"] = "SPD", ["vert"] = "GS" } };
        src.State["at"] = "RETARD";
        Assert.True(g.Other("RETARD", false, At(0), src.Line(new() { ["at"] = "SPD", ["vert"] = "GS" })));
        Assert.True(g.Cue("1 right", interrupt: true, 0, At(0.5)));   // cuts RETARD: it waits to be said again
        var afterRetard = new Dictionary<string, string>(src.State);
        src.State["vert"] = "PIT";
        Assert.False(g.Other("PIT", false, At(0.6), src.Line(afterRetard)));
        open = false;
        Assert.Equal(new[] { "RETARD", "PIT" }, g.Due(At(2)));
    }

    [Fact]
    public void A_recompose_that_throws_says_the_newest_line_as_it_came_and_other_keys_are_untouched()
    {
        var open = true;
        var g = Gate(() => open);
        g.Cue("Flare", false, 5, At(0));
        g.Other("RETARD", false, At(0.1), HeldLine.Recomposed("fma", () => throw new InvalidOperationException()));
        g.Other("On ground", false, At(0.2), HeldLine.ForVariable("SIM_ON_GROUND"));
        g.Other("PIT", false, At(0.3), HeldLine.Recomposed("fma", () => "never asked"));
        open = false;
        Assert.Equal(new[] { "On ground", "PIT" }, g.Due(At(1)));
    }

    [Fact]
    public void Announce_with_a_HeldLine_reaches_the_test_doubles_as_Announce()
    {
        var speech = new SpeechCapture();
        speech.Announce("80 knots.", HeldLine.Passing);
        Assert.Equal(new[] { ("80 knots.", false) }, speech.Spoken.Select(s => (s.Text, s.Interrupted)));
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
        Assert.False(g.IsOpenAt(At(0)));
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

    // ---- The 2026-12-07 landing (C680, EGLL 27R): the release at "Rollout guidance complete" (CUE-2) ---------------

    // Voiced lengths measured 2026-12-07 through SpokenLength.Seconds (System.Speech, Rate 0, trailing silence trimmed).
    private static readonly Dictionary<string, double> MeasuredEgll = new()
    {
        ["79"] = 1.03, ["Prepare to flare"] = 1.02, ["AP Button: Off"] = 1.70, ["Yaw damper off."] = 1.03,
        ["Flare"] = 0.60, ["RETARD"] = 0.60, ["Touchdown"] = 0.78, ["Visual guidance off"] = 1.24,
        ["On ground"] = 0.75, ["Rollout guidance"] = 1.15, ["Glideslope lost"] = 1.24, ["PIT, VALTS armed"] = 1.50,
        ["95 knots."] = 1.34, ["Glideslope alive"] = 1.22, ["Airborne"] = 0.69, ["80 knots."] = 0.82,
        ["70 knots."] = 1.13, ["60 knots."] = 1.08, ["Advisory: NO TAKEOFF"] = 2.01, ["50 knots."] = 0.96,
        ["40 knots."] = 0.95, ["Advisory: ANTI-ICE ON ALL"] = 2.13, ["Advisory: APU BLD VALVE CLOSED"] = 3.11,
        ["Rollout guidance complete"] = 1.58, ["RETARD off"] = 0.83, ["Autothrottle: Off"] = 1.60,
    };

    // Seconds after 18:25:00, from the dev server's /speech 3136-3204 (C680-BUGS.md, "Speech flood through the flare
    // and rollout", live check EGLL 27R). Each line carries the HeldLine its source now gives it (null where the
    // source gives none: the AP and yaw damper rows, the hotkey readout); visual guidance's holds as at ESIB.
    private static CueTimeline.Line[] LandingEgll20261207(bool held, Func<string, bool>? casShows = null, EgllFma? fmaSource = null)
    {
        HeldLine? Fma(string line) => held ? fmaSource?.HeldFor(line) ?? HeldLine.Replaces(EgllFma.Key) : null;
        var ground = held ? HeldLine.ForVariable("SIM_ON_GROUND") : null;
        var gs = held ? HeldLine.ForVariable("MON_GlideSlopeAlive") : null;
        var speed = held ? HeldLine.Passing : null;
        HeldLine? Cas(string line) => held
            ? new HeldLine { Supersedes = "cas:" + line, StillTrue = () => casShows?.Invoke(line) ?? true }
            : null;
        return new CueTimeline.Line[]
        {
            new(39.044, "79", Cue: false, Interrupt: true),
            new(39.871, "Prepare to flare", Cue: true, Interrupt: false, Hold: 1.3),
            new(40.292, "AP Button: Off", Cue: false, Interrupt: false),
            new(40.297, "Yaw damper off.", Cue: false, Interrupt: false),
            new(40.820, "Flare", Cue: true, Interrupt: false, Hold: 0.6),
            new(42.196, "RETARD", Cue: false, Interrupt: false, Held: Fma("RETARD")),
            new(44.063, "Touchdown", Cue: true, Interrupt: false, Hold: 0.9),
            new(44.089, "Visual guidance off", Cue: true, Interrupt: false),
            new(44.098, "On ground", Cue: false, Interrupt: false, Held: ground),
            new(44.128, "Rollout guidance", Cue: true, Interrupt: false),
            new(45.031, "Glideslope lost", Cue: false, Interrupt: false, Held: gs),
            new(45.369, "PIT, VALTS armed", Cue: false, Interrupt: false, Held: Fma("PIT, VALTS armed")),
            new(46.048, "95 knots.", Cue: false, Interrupt: false, Held: speed),
            new(46.0481, "Glideslope alive", Cue: false, Interrupt: false, Held: gs),
            new(46.049, "Airborne", Cue: false, Interrupt: false, Held: ground),
            new(48.059, "Glideslope lost", Cue: false, Interrupt: false, Held: gs),
            new(49.048, "On ground", Cue: false, Interrupt: false, Held: ground),
            new(50.040, "80 knots.", Cue: false, Interrupt: false, Held: speed),
            new(51.067, "70 knots.", Cue: false, Interrupt: false, Held: speed),
            new(52.051, "60 knots.", Cue: false, Interrupt: false, Held: speed),
            new(52.070, "Advisory: NO TAKEOFF", Cue: false, Interrupt: false, Held: Cas("Advisory: NO TAKEOFF")),
            new(53.053, "50 knots.", Cue: false, Interrupt: false, Held: speed),
            new(54.058, "40 knots.", Cue: false, Interrupt: false, Held: speed),
            new(54.147, "Advisory: ANTI-ICE ON ALL", Cue: false, Interrupt: false, Held: Cas("Advisory: ANTI-ICE ON ALL")),
            new(54.1471, "Advisory: APU BLD VALVE CLOSED", Cue: false, Interrupt: false, Held: Cas("Advisory: APU BLD VALVE CLOSED")),
            new(54.158, "Rollout guidance complete", Cue: true, Interrupt: true),
            new(54.449, "RETARD off", Cue: false, Interrupt: false, Held: Fma("RETARD off")),
            new(55.035, "Autothrottle: Off", Cue: false, Interrupt: false),
        };
    }

    // Open from visual guidance's "Prepare to flare" until the landing assist lets go with "Rollout guidance complete".
    private const double EgllClose = 54.158;
    private static bool WindowOpenEgll(double t) => t >= 39.871 && t < EgllClose;

    private static List<CueTimeline.Spoken> ReleasedAtClose(List<CueTimeline.Spoken> spoken) =>
        spoken.Where(s => s.Released && s.HandedAt >= EgllClose && s.HandedAt < EgllClose + 0.2).ToList();

    [Fact]
    public void The_2026_12_07_EGLL_landing_without_HeldLines_releases_every_held_line_at_the_close()
    {
        var spoken = CueTimeline.Run(LandingEgll20261207(held: false), WindowOpenEgll, t => MeasuredEgll[t], gate: true);
        CueTimeline.Print(output, spoken);
        var atClose = ReleasedAtClose(spoken);
        output.WriteLine($"released at the close: {atClose.Count}");
        Assert.True(atClose.Count >= 12, $"{atClose.Count} released at the close");
        Assert.Contains(atClose, s => s.Text == "95 knots.");
        Assert.Contains(atClose, s => s.Text == "Airborne");
    }

    [Fact]
    public void The_2026_12_07_EGLL_landing_releases_only_lines_still_current_and_none_twice()
    {
        var dropped = new List<string>();
        var fma = new EgllFma();
        var script = LandingEgll20261207(held: true, fmaSource: fma);
        var spoken = CueTimeline.Run(script, WindowOpenEgll, EgllLength, gate: true, dropped, fma.At);
        CueTimeline.Print(output, spoken);
        var atClose = ReleasedAtClose(spoken);
        output.WriteLine($"released at the close: {atClose.Count}: {string.Join(" | ", atClose.Select(s => s.Text))}");
        output.WriteLine($"dropped: {string.Join(" | ", dropped)}");

        Assert.InRange(atClose.Count, 1, 5);
        // No speed callout said late, no superseded state: one ground state, one glideslope state, each the newest.
        Assert.DoesNotContain(spoken, s => s.Released && s.Text.EndsWith(" knots."));
        Assert.DoesNotContain(spoken, s => s.Released && (s.Text == "Airborne" || s.Text == "Glideslope alive"));
        Assert.Single(spoken, s => s.Released && s.Text == "On ground");
        Assert.Single(spoken, s => s.Released && s.Text == "Glideslope lost");
        // The held FMA lines (RETARD, then PIT, VALTS armed) are one line naming both slots, the autothrottle still in
        // RETARD: the vertical change never drops the autothrottle's (CUE-2). Said once.
        Assert.Single(spoken, s => s.Released && s.Text == "RETARD, PIT, VALTS armed");
        Assert.DoesNotContain(spoken, s => s.Text is "RETARD" or "PIT, VALTS armed");
        // No line said twice.
        Assert.DoesNotContain(spoken.GroupBy(s => (s.Text, s.HandedAt)), gr => gr.Count() > 1);
        // Cues still never delayed or cut by another line in the window, and nothing lost that was not dropped.
        var r = CueTimeline.Judge(spoken, script, WindowOpenEgll);
        Assert.Empty(r.DelayedCues);
        Assert.Empty(r.CuesCutByOthers);
        // (The FMA's newest held line is heard as the one recomposed line, not in its own words.)
        Assert.All(r.NeverHeardInFull.Where(text => text != "PIT, VALTS armed"), text => Assert.Contains(text, dropped));
    }

    // The recomposed FMA line was never said live: its length is the two lines it says, as measured, summed.
    private static double EgllLength(string text) =>
        text == "RETARD, PIT, VALTS armed" ? MeasuredEgll["RETARD"] + MeasuredEgll["PIT, VALTS armed"] : MeasuredEgll[text];

    /// <summary>
    /// The C680 FMA through the EGLL landing, through the real <see cref="C680FmaFeed"/>: its rows change 300 ms
    /// (the settle, C680-42) before each FMA line of the speech log, so the feed's settled reading follows the replay
    /// clock. The log has only the changes; the starting state (SPD, LOC, GS) is assumed, and only the changed slots
    /// matter to what is said.
    /// </summary>
    internal sealed class EgllFma
    {
        public static readonly string Key = C680FmaFeed.HeldKey;

        private static readonly Dictionary<string, string> Start = new()
        {
            ["session"] = "s1", ["state"] = "ok", ["lateralActive"] = "LOC", ["lateralArmed"] = "NONE",
            ["verticalActive"] = "GS", ["verticalArmed"] = "NONE", ["verticalApproachArmed"] = "NONE",
            ["verticalAltitudeArmed"] = "NONE", ["altitudeCaptureArmed"] = "0", ["vnavState"] = "OFF",
            ["vnavPathMode"] = "None", ["atStatus"] = "On", ["atActive"] = "SPD", ["atArmed"] = "", ["cws"] = "0",
        };

        // Each FMA line of the speech log, its time and the rows that changed for it.
        private static readonly (double T, string Line, Dictionary<string, string> Set)[] Changes =
        {
            (42.196, "RETARD", new() { ["atActive"] = "RETARD" }),
            (45.369, "PIT, VALTS armed", new() { ["verticalActive"] = "PITCH", ["verticalAltitudeArmed"] = "ALTS",
                ["altitudeCaptureArmed"] = "1", ["vnavState"] = "ARMED" }),
            (54.449, "RETARD off", new() { ["atActive"] = "" }),
        };

        public readonly C680FmaFeed Feed = new(_ => { });
        private int applied = -1;   // -1: no rows yet

        private static string[] RowsAfter(int change)
        {
            var rows = new Dictionary<string, string>(Start);
            for (int i = 0; i <= change; i++)
                foreach (var kv in Changes[i].Set) rows[kv.Key] = kv.Value;
            return rows.Select(kv => kv.Key + "=" + kv.Value).ToArray();
        }

        private static C680FmaReading ReadingAfter(int change) =>
            C680FmaText.Read(C680FmaData.Parse(RowsAfter(change), out _)!);

        /// <summary>The HeldLine the feed gives an FMA line of the log: a change from the reading before it.</summary>
        public HeldLine HeldFor(string line)
        {
            int i = Array.FindIndex(Changes, c => c.Line == line);
            Assert.Equal(line, C680FmaSpeech.Change(ReadingAfter(i - 1), ReadingAfter(i)));   // the script says what the feed says
            return Feed.HeldSince(ReadingAfter(i - 1), Ms(Changes[i].T));
        }

        private static long Ms(double t) => (long)Math.Round(t * 1000);

        /// <summary>The replay clock: the rows due by <paramref name="t"/> reach the feed, which samples as the monitor does.</summary>
        public void At(double t)
        {
            if (applied < 0)
            {
                Feed.Rows(RowsAfter(-1));
                Feed.Next(true, Ms(t), false);   // the silent baseline (C680-41)
                applied = 0;
            }
            while (applied < Changes.Length && Changes[applied].T - 0.3 <= t)
            {
                Feed.Rows(RowsAfter(applied));
                Feed.Next(true, Ms(Changes[applied].T - 0.3), false);
                applied++;
            }
            Feed.Next(true, Ms(t), false);
        }
    }

    [Fact]
    public void The_2026_12_07_EGLL_landing_drops_an_advisory_the_CAS_no_longer_shows()
    {
        var dropped = new List<string>();
        var fma = new EgllFma();
        var spoken = CueTimeline.Run(LandingEgll20261207(held: true, casShows: line => line != "Advisory: NO TAKEOFF", fma),
            WindowOpenEgll, EgllLength, gate: true, dropped, fma.At);
        CueTimeline.Print(output, spoken);
        output.WriteLine($"dropped: {string.Join(" | ", dropped)}");
        Assert.DoesNotContain(spoken, s => s.Text == "Advisory: NO TAKEOFF");
        Assert.Contains("Advisory: NO TAKEOFF", dropped);
        Assert.Contains(spoken, s => s.Released && s.Text == "Advisory: APU BLD VALVE CLOSED");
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
    /// <param name="Asked">A line the pilot asked for with a key (CUE-3): handed over through <see cref="GuidanceCuePriority.Asked"/>.</param>
    public sealed record Line(double T, string Text, bool Cue, bool Interrupt, double Hold = 0, HeldLine? Held = null,
        bool Asked = false);
    public sealed record Spoken(string Text, bool Cue, double HandedAt, double Start, double End, bool Cut, bool Released = false);
    public sealed record Report(List<(string Text, double DelayS)> DelayedCues, List<string> CuesCutByOthers,
        List<string> NeverHeardInFull);

    private static readonly DateTime T0 = new(2026, 12, 7, 12, 45, 0, DateTimeKind.Utc);

    /// <param name="clock">Told the replay time before every line and release tick, so a source's state can follow it.</param>
    public static List<Spoken> Run(IEnumerable<Line> lines, Func<double, bool> open, Func<string, double> length, bool gate,
        List<string>? dropped = null, Action<double>? clock = null)
    {
        double now = 0;
        var g = new GuidanceCuePriority(length, SpokenLength.Margin);
        g.AddHolder(() => open(now));
        if (dropped != null) g.Dropped = dropped.Add;
        var handed = new List<(string Text, bool Cue, bool Interrupt, double At, double Seconds, bool Released)>();
        double Seconds(string text, bool cue) => length(text);
        void Release(double t)
        {
            foreach (var l in g.Due(T0.AddSeconds(t))) handed.Add((l, false, false, t, length(l), true));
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
                clock?.Invoke(now);
                if (!gate) { handed.Add((l.Text, l.Cue, l.Interrupt, l.T, Seconds(l.Text, l.Cue), false)); continue; }
                if (l.Cue)
                {
                    handed.Add((l.Text, true, g.Cue(l.Text, l.Interrupt, l.Hold, T0.AddSeconds(l.T)), l.T, Seconds(l.Text, true), false));
                    Release(l.T);
                }
                else if (l.Asked)
                {
                    handed.Add((l.Text, false, g.Asked(l.Text, l.Interrupt, T0.AddSeconds(l.T)), l.T, length(l.Text), false));
                }
                else
                {
                    Release(l.T);
                    if (g.Other(l.Text, l.Interrupt, T0.AddSeconds(l.T), l.Held))
                        handed.Add((l.Text, false, l.Interrupt, l.T, length(l.Text), false));
                }
            }
            now = tickT + 0.1;
            clock?.Invoke(now);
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
            spoken.Add(new Spoken(h.Text, h.Cue, h.At, start, start + h.Seconds, Cut: false, h.Released));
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
                $"handed {s.HandedAt,7:0.000}  speaks {s.Start,7:0.000}-{s.End,7:0.000}  {(s.Cue ? "CUE  " : s.Released ? "rels " : "other")} {(s.Cut ? "cut " : "    ")} {s.Text}"));
    }
}
