using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Navigation;
using Xunit;
using Xunit.Abstractions;

namespace MSFSBlindAssist.Tests;

/// <summary>
/// CUE-3: the flare/rollout cue hold never holds the pilot's own keys (<see cref="GuidanceCuePriority.Asked"/>), lets
/// go by itself with no cue for <see cref="GuidanceCuePriority.HoldWithoutCue"/>, and ends when the landing rollout
/// stops on the runway (<see cref="RolloutExitGate.IsStandstill"/>). The KMIA 09 stop of 2026-12-14 replayed.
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
        // The bracket key's echo goes now, politely: it follows the cue in the reader and never cuts it.
        Assert.False(g.Asked("output", interrupt: true, At(0.3)));
        Assert.Equal(1, g.WaitingCount);   // only the other line waits
        Assert.Empty(g.Due(At(1)));        // the cue, then the echo, are still speaking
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

    // ---- 3. A rollout that stopped ends the hold ----------------------------------------------------------------

    [Fact]
    public void Standstill_comes_below_3_knots_and_ends_only_at_10()
    {
        Assert.False(RolloutExitGate.IsStandstill(false, 30, 10));
        Assert.True(RolloutExitGate.IsStandstill(false, 2.9, 10));
        Assert.True(RolloutExitGate.IsStandstill(true, 5, 10));     // creeping: still stopped
        Assert.True(RolloutExitGate.IsStandstill(true, 9.9, 10));
        Assert.False(RolloutExitGate.IsStandstill(true, 10, 10));   // rolling again
        Assert.False(RolloutExitGate.IsStandstill(false, 5, 10));   // slowing, not yet stopped
    }

    // ---- The KMIA 09 stop (C680, 2026-12-14) --------------------------------------------------------------------

    // Seconds after 12:32:40. The aircraft slows from 40 kt to a stop at 12:32:50 (the speed profile is a straight
    // line: the log has the stop, not the deceleration), where exit guidance says "Stopped on the runway. Taxiway U
    // is 850 metres ahead. Continue ahead when ready." and stays in LandingRollout. From 12:32:52.952 the pilot's
    // bracket presses: the speech log's "held: output" (52.952), "held: cancelled" (53.571), "held: input" and on,
    // and a CAS line from the aircraft. Lengths are not measured: one second a line, the stop call 4.6 s.
    private static double GroundSpeed(double t) => t >= 10 ? 0 : 40 - 4 * t;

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

    // Exit guidance's holder: LandingRollout, and (with the fix) not stopped on the runway.
    private static Func<double, bool> RolloutHolder(bool endsAtStop)
    {
        bool still = false;
        double last = double.MinValue;
        return t =>
        {
            if (!endsAtStop) return true;
            if (t != last) { still = RolloutExitGate.IsStandstill(still, GroundSpeed(t), 10); last = t; }
            return !still;
        };
    }

    [Fact]
    public void The_KMIA_stop_before_held_the_pilots_own_bracket_echoes()
    {
        var spoken = CueTimeline.Run(Kmia(asked: false), RolloutHolder(endsAtStop: false), Length, gate: true);
        CueTimeline.Print(output, spoken);
        Assert.Contains(spoken, s => s.Text == "output" && s.Released);
        Assert.Contains(spoken, s => s.Text == "cancelled" && s.Released);
    }

    [Fact]
    public void The_KMIA_stop_now_says_every_bracket_echo_at_once_and_holds_nothing_once_stopped()
    {
        var spoken = CueTimeline.Run(Kmia(asked: true), RolloutHolder(endsAtStop: true), Length, gate: true);
        CueTimeline.Print(output, spoken);
        Assert.DoesNotContain(spoken, s => s.Released);
        foreach (var key in new[] { "output", "cancelled", "input", "Heading 092" })
        {
            var s = Assert.Single(spoken, x => x.Text == key);
            Assert.True(s.Start - s.HandedAt < 1e-6, $"{key} started {s.Start - s.HandedAt:0.00} s late");
        }
    }

    [Fact]
    public void The_KMIA_stop_ends_the_hold_for_other_lines_too()
    {
        // The stop alone, the pilot's keys unmarked: the CAS line after the stop is not held either.
        var spoken = CueTimeline.Run(Kmia(asked: false), RolloutHolder(endsAtStop: true), Length, gate: true);
        CueTimeline.Print(output, spoken);
        Assert.DoesNotContain(spoken, s => s.Released);
    }
}
