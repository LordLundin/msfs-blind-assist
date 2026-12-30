using MSFSBlindAssist.Accessibility;
using Xunit;
using Xunit.Abstractions;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// CUE-3: the flare's cue hold never holds, delays or repeats the pilot's own keys
/// (<see cref="GuidanceCuePriority.Asked"/>), lets go by itself with no cue for
/// <see cref="GuidanceCuePriority.HoldWithoutCue"/>, and there is none on the rollout. The KMIA 09 stop of 2026-12-14 replayed.
/// </summary>
public class GuidanceCuePriorityPilotKeysTests
{
    private readonly ITestOutputHelper output;
    public GuidanceCuePriorityPilotKeysTests(ITestOutputHelper output) => this.output = output;

    private static readonly DateTime T0 = new(2026, 12, 14, 12, 32, 40, DateTimeKind.Utc);
    private static DateTime At(double s) => T0.AddSeconds(s);

    private static GuidanceCuePriority Gate(Func<bool> open)
    {
        var g = new GuidanceCuePriority(_ => 1.0);
        g.AddHolder(open);
        return g;
    }

    // ---- 1. The pilot's own keys are never held -----------------------------------------------------------------

    [Fact]
    public void A_line_the_pilot_asked_for_passes_while_other_lines_wait()
    {
        var g = Gate(() => true);
        g.Cue("Rollout guidance", false, 5, At(0));
        Assert.False(g.Other("Advisory: NO TAKEOFF", false, At(0.2)));   // waits behind the cue
        // The bracket key's echo goes now and waits for nothing, the cue still speaking included.
        Assert.True(g.Asked("output", interrupt: true, At(0.3)));
        Assert.Equal(1, g.WaitingCount);   // only the other line waits
        Assert.Empty(g.Due(At(1)));        // the echo is still speaking
        Assert.Equal(new[] { "Advisory: NO TAKEOFF" }, g.Due(At(1.31)));
    }

    [Fact]
    public void A_line_the_pilot_asked_for_interrupts_as_asked_when_no_cue_speaks_and_what_it_cuts_is_said_again()
    {
        var g = Gate(() => true);
        g.Cue("Rollout guidance", false, 1, At(0));
        Assert.Equal(Array.Empty<string>(), g.Due(At(0.5)));
        Assert.True(g.Other("Glideslope lost", false, At(1.1)));            // 1.1 to 2.1
        Assert.True(g.Asked("60 knots", interrupt: true, At(1.5)));          // cuts it
        Assert.Equal(new[] { "Glideslope lost" }, g.Due(At(2.51)));          // said again, in full, after
    }

    [Fact]
    public void A_line_the_pilot_asked_for_goes_ahead_of_lines_already_waiting()
    {
        var g = Gate(() => true);
        g.Cue("Flare", false, 0.6, At(0));
        g.Other("RETARD", false, At(0.1));
        g.Other("Autothrottle: Disconnected", false, At(0.2));
        Assert.Equal(2, g.WaitingCount);
        Assert.True(g.Asked("cancelled", interrupt: true, At(0.7)));   // the cue has finished: as asked
        Assert.Equal(2, g.WaitingCount);
    }

    [Fact]
    public void A_line_the_pilot_asked_for_is_never_said_again_once_the_next_key_cuts_it()
    {
        var g = Gate(() => true);
        g.Cue("Flare", false, 0.5, At(0));
        Assert.True(g.Asked("output", interrupt: true, At(1)));
        Assert.True(g.Asked("33", interrupt: true, At(1.2)));   // the readout cuts the echo before it
        Assert.Equal(0, g.WaitingCount);
        Assert.Empty(g.Due(At(5)));
    }

    [Fact]
    public void A_readout_a_cue_cuts_is_not_said_again_seconds_late()
    {
        var g = Gate(() => true);
        var dropped = new List<string>();
        g.Dropped = dropped.Add;
        g.Cue("Prepare to flare", false, 0.5, At(0));
        Assert.True(g.Asked("67", interrupt: true, At(1)));
        Assert.True(g.Cue("Flare", false, 0.6, At(1.3)));       // the cue is still never delayed
        Assert.Empty(g.Due(At(5)));
        Assert.Equal(new[] { "67" }, dropped);
    }

    // The DA40 XLS's flare at KABQ 08, 2026-12-30: seconds after 16:28:34, from the speech log. "67" came again at
    // 36.514 and "output" at 40.190, 42.060, 51.275 and 52.251, none of them asked for.
    [Fact]
    public void The_KABQ_flare_says_every_key_once()
    {
        var lines = new CueTimeline.Line[]
        {
            new(0.301, "output", Cue: false, Interrupt: true, Asked: true),
            new(0.478, "67", Cue: false, Interrupt: true, Asked: true),
            new(1.142, "Prepare to flare", Cue: true, Interrupt: false, Hold: 1.3),
            new(3.886, "Flare", Cue: true, Interrupt: false, Hold: 0.6),
            new(5.094, "output", Cue: false, Interrupt: true, Asked: true),
            new(5.276, "33", Cue: false, Interrupt: true, Asked: true),
            new(6.251, "Nose up", Cue: true, Interrupt: false, Hold: 0.8),
            new(6.748, "Sinking", Cue: true, Interrupt: false, Hold: 1.0),
            new(8.900, "13", Cue: false, Interrupt: true, Asked: true),
            new(10.941, "Glideslope lost", Cue: false, Interrupt: false),
            new(11.549, "Nose up", Cue: true, Interrupt: false, Hold: 0.8),
        };
        var spoken = CueTimeline.Run(lines, _ => true, _ => 1.0, gate: true);
        CueTimeline.Print(output, spoken);
        Assert.Equal(2, spoken.Count(s => s.Text == "output"));
        foreach (var height in new[] { "67", "33", "13" }) Assert.Single(spoken, s => s.Text == height);
        // A line from elsewhere a cue cut is still said again (CUE-1).
        Assert.Contains(spoken, s => s.Text == "Glideslope lost" && s.Released);
    }

    [Fact]
    public void With_the_window_closed_a_line_the_pilot_asked_for_passes_as_it_came()
    {
        var g = Gate(() => false);
        Assert.True(g.Asked("input", interrupt: true, At(0)));
        Assert.False(g.Asked("Heading 270", interrupt: false, At(0.1)));
        Assert.Equal(0, g.WaitingCount);
    }

    [Fact]
    public void A_pilot_asked_scope_marks_only_its_own_thread_until_disposed_and_counts_for_a_second()
    {
        var announcer = new SpeechCapture();
        Assert.Null(ScreenReaderAnnouncer.PilotAskedSince);
        using (announcer.PilotAsked())
        {
            var since = ScreenReaderAnnouncer.PilotAskedSince;
            Assert.NotNull(since);
            Assert.True(ScreenReaderAnnouncer.CountsAsAsked(since, since!.Value.AddMilliseconds(30)));
            // A hotkey that opens a modal window keeps the scope open; a line a second later is not its answer.
            Assert.False(ScreenReaderAnnouncer.CountsAsAsked(since, since.Value.AddSeconds(1.01)));
            DateTime? other = DateTime.MinValue;
            var t = new Thread(() => other = ScreenReaderAnnouncer.PilotAskedSince);
            t.Start();
            t.Join();
            Assert.Null(other);
        }
        Assert.Null(ScreenReaderAnnouncer.PilotAskedSince);
        Assert.False(ScreenReaderAnnouncer.CountsAsAsked(null, DateTime.UtcNow));
        default(ScreenReaderAnnouncer.PilotAskedScope).Dispose();   // no scope: ends nothing
    }

    [Fact]
    public void A_nested_pilot_asked_scope_restores_the_outer_one()
    {
        var announcer = new SpeechCapture();
        using (announcer.PilotAsked())
        {
            var outer = ScreenReaderAnnouncer.PilotAskedSince;
            using (announcer.PilotAsked()) { }
            Assert.Equal(outer, ScreenReaderAnnouncer.PilotAskedSince);
        }
        Assert.Null(ScreenReaderAnnouncer.PilotAskedSince);
    }

    // ---- 2. The hold lets go by itself --------------------------------------------------------------------------

    [Fact]
    public void A_holder_with_no_cue_keeps_the_window_open_only_HoldWithoutCue_past_the_last_cue()
    {
        var g = Gate(() => true);
        g.Cue("Rollout guidance", false, 1, At(0));
        Assert.True(g.IsOpenAt(At(15)));
        Assert.False(g.IsOpenAt(At(15.01)));
        // A line held while the cue spoke is released by then, and a new line passes as it came.
        g.Other("Advisory: NO TAKEOFF", false, At(0.5));
        Assert.Equal(new[] { "Advisory: NO TAKEOFF" }, g.Due(At(1.01)));
        Assert.True(g.Other("Master caution", false, At(16)));
        // The next cue opens it again.
        g.Cue("Taxiway U, turn left", false, 1, At(20));
        Assert.True(g.IsOpenAt(At(20.5)));
        Assert.False(g.Other("Caution: CHECK", false, At(20.5)));
    }

    [Fact]
    public void Lines_held_when_the_time_runs_out_are_all_released()
    {
        var g = Gate(() => true);
        g.Cue("Stopped on the runway", false, 4.6, At(0));
        g.Other("one", false, At(1));
        g.Other("two", false, At(2));
        Assert.Equal(new[] { "one" }, g.Due(At(4.61)));
        Assert.Empty(g.Due(At(5)));                       // "one" speaks, the window still open
        Assert.Equal(new[] { "two" }, g.Due(At(15.02)));  // let go: what waits goes
        Assert.Equal(0, g.WaitingCount);
    }

    [Fact]
    public void A_window_first_seen_open_with_no_cue_counts_from_then()
    {
        bool open = false;
        var g = Gate(() => open);
        g.Cue("Taxiway B, left turn", true, 0, At(0));   // a taxi cue, window closed
        open = true;
        Assert.True(g.IsOpenAt(At(100)));
        Assert.True(g.IsOpenAt(At(115)));
        Assert.False(g.IsOpenAt(At(115.01)));
        open = false;
        Assert.False(g.IsOpenAt(At(116)));
        open = true;
        Assert.True(g.IsOpenAt(At(200)));   // a new opening counts again
    }

    [Fact]
    public void The_time_limit_is_longer_than_every_cue_gap_measured_inside_the_window()
    {
        // EGLL 27R 2026-12-07: "Rollout guidance" 44.128 to "Rollout guidance complete" 54.158, no cue between.
        Assert.True(GuidanceCuePriority.HoldWithoutCue > TimeSpan.FromSeconds(54.158 - 44.128));
        // The KMIA stop's pilot echoes waited 20 s: the limit ends a hold sooner.
        Assert.True(GuidanceCuePriority.HoldWithoutCue < TimeSpan.FromSeconds(20));
    }

    // ---- The KMIA 09 stop (C680, 2026-12-14) --------------------------------------------------------------------

    // Seconds after 12:32:40. The aircraft slows from 40 kt to a stop at 12:32:50 (the speed profile is a straight
    // line: the log has the stop, not the deceleration), where exit guidance says "Stopped on the runway. Taxiway U
    // is 850 metres ahead. Continue ahead when ready." and stays in LandingRollout. From 12:32:52.952 the pilot's
    // bracket presses: the speech log's "held: output" (52.952), "held: cancelled" (53.571), "held: input" and on,
    // and a CAS line from the aircraft. Lengths are not measured: one second a line, the stop call 4.6 s.
    private static CueTimeline.Line[] Kmia(bool asked) => new CueTimeline.Line[]
    {
        new(0.0, "60 knots.", Cue: false, Interrupt: false),
        new(10.0, "Stopped on the runway. Taxiway U is 850 metres ahead. Continue ahead when ready.", Cue: true, Interrupt: false, Hold: 4.6),
        new(11.0, "Advisory: NO TAKEOFF", Cue: false, Interrupt: false),
        new(12.952, "output", Cue: false, Interrupt: true, Asked: asked),
        new(13.571, "cancelled", Cue: false, Interrupt: true, Asked: asked),
        new(15.2, "input", Cue: false, Interrupt: true, Asked: asked),
        new(16.0, "Heading 092", Cue: false, Interrupt: true, Asked: asked),
    };

    private static double Length(string text) => text.StartsWith("Stopped on the runway") ? 4.6 : 1.0;

    // On the rollout: a holder until 2026-12-30, none since.
    private static Func<double, bool> RolloutHolder(bool holdsRollout) => _ => holdsRollout;

    [Fact]
    public void The_KMIA_stop_before_held_the_pilots_own_bracket_echoes()
    {
        var spoken = CueTimeline.Run(Kmia(asked: false), RolloutHolder(holdsRollout: true), Length, gate: true);
        CueTimeline.Print(output, spoken);
        Assert.Contains(spoken, s => s.Text == "output" && s.Released);
        Assert.Contains(spoken, s => s.Text == "cancelled" && s.Released);
    }

    [Fact]
    public void The_KMIA_stop_now_says_every_bracket_echo_at_once_and_holds_nothing()
    {
        var spoken = CueTimeline.Run(Kmia(asked: true), RolloutHolder(holdsRollout: false), Length, gate: true);
        CueTimeline.Print(output, spoken);
        Assert.DoesNotContain(spoken, s => s.Released);
        foreach (var key in new[] { "output", "cancelled", "input", "Heading 092" })
        {
            var s = Assert.Single(spoken, x => x.Text == key);
            Assert.True(s.Start - s.HandedAt < 1e-6, $"{key} started {s.Start - s.HandedAt:0.00} s late");
        }
    }

    // "Checking the ground speed to know how much to slow down" (the user, 2026-12-30): a key said the moment it is
    // pressed, in the middle of a flare word or an exit call, and other lines as they come once on the runway.
    [Fact]
    public void A_ground_speed_asked_for_on_the_rollout_waits_for_nothing()
    {
        var lines = new CueTimeline.Line[]
        {
            new(0.0, "Taxiway U, turn left in 300 metres", Cue: true, Interrupt: false, Hold: 2.5),
            new(0.3, "Advisory: NO TAKEOFF", Cue: false, Interrupt: false),
            new(0.6, "output", Cue: false, Interrupt: true, Asked: true),
            new(0.8, "62 knots", Cue: false, Interrupt: true, Asked: true),
        };
        foreach (bool flare in new[] { false, true })
        {
            var spoken = CueTimeline.Run(lines, _ => flare, _ => 1.0, gate: true);
            var speed = Assert.Single(spoken, s => s.Text == "62 knots");
            Assert.True(speed.Start - speed.HandedAt < 1e-6);
            Assert.False(speed.Cut);
        }
    }
}
