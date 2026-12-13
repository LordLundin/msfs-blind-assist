using System.Collections.Generic;
using System.Linq;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.C680;
using MSFSBlindAssist.FirstOfficer.Models;
using Xunit;

namespace MSFSBlindAssist.Tests.FirstOfficer.C680;

/// <summary>
/// The Citation Sovereign+ First Officer's structure: every flow and its action group are one build, every
/// control a step writes is one the definition has, the cuts are guarded (FO-25), the gear lines end on their
/// read-only wait (FO-13), and the read-back is the aircraft's own checklist with the flow's lines linked.
/// </summary>
public class C680FoStructureTests
{
    private static readonly SkywardC680Definition Def = new();

    [Fact]
    public void There_is_one_flow_per_phase_and_its_action_group_holds_exactly_its_action_lines()
    {
        var phases = C680FoTestData.Phases();
        Assert.Equal(15, phases.Count);
        Assert.Equal(phases.Count, phases.Select(p => p.Id).Distinct().Count());
        foreach (var phase in phases)
        {
            var lineIds = phase.Items.Select(i => i.Id).ToList();
            Assert.Equal(lineIds.Count, lineIds.Distinct().Count());
            // FO-7: no action line without the step that delivers it.
            foreach (string id in lineIds)
                Assert.Contains(phase.Steps, s => s.CompletesChecklistItemId == id);
        }
    }

    [Fact]
    public void Step_and_line_ids_are_unique_across_the_whole_profile()
    {
        var stepIds = C680FoTestData.Phases().SelectMany(p => p.Steps).Select(s => s.Id).ToList();
        Assert.Equal(stepIds.Count, stepIds.Distinct().Count());
        var itemIds = C680FoTestData.StandInGroups().SelectMany(g => g.Items).Select(i => i.Id).ToList();
        Assert.Equal(itemIds.Count, itemIds.Distinct().Count());
    }

    [Fact]
    public void Every_control_a_step_writes_is_a_definition_variable()
    {
        var vars = Def.GetVariables();
        foreach (var step in C680FoTestData.Phases().SelectMany(p => p.Steps))
        {
            var keys = step.ActionType switch
            {
                FlowStepActionType.SetSwitch => new[] { step.EventName! },
                FlowStepActionType.SetSwitchMultiple => step.MultiActions.Select(m => m.EventName).ToArray(),
                _ => System.Array.Empty<string>(),
            };
            foreach (string key in keys)
                Assert.True(vars.ContainsKey(key), $"{step.Id} writes {key}, which the definition does not have");
        }
    }

    [Fact]
    public void Every_field_a_step_or_line_reads_is_answered_by_the_evaluator()
    {
        var vars = Def.GetVariables();
        var synthetic = typeof(C680FoStateEvaluator).GetFields()
            .Where(f => f.IsLiteral && f.FieldType == typeof(string)).Select(f => (string)f.GetRawConstantValue()!).ToHashSet();
        var fields = C680FoTestData.Phases().SelectMany(p => p.Steps).Select(s => s.ConditionFieldName)
            .Concat(C680FoTestData.StandInGroups().SelectMany(g => g.Items).Select(i => i.StateFieldName))
            .OfType<string>().Distinct();
        foreach (string field in fields)
            Assert.True(vars.ContainsKey(field) || synthetic.Contains(field), $"{field} is neither a definition variable nor a synthetic field");
    }

    [Fact]
    public void A_multi_switch_step_reads_set_exactly_when_every_switch_it_writes_is_set()
    {
        // After Landing's "Landing and recognition lights: off" read only the landing lights (flight 2026-12-13).
        // Steps whose field reads the switches' result, not the switches: the generators read on line, the trims
        // set through their *_SET rows read on the trim gauges.
        var readsResult = new HashSet<string> { "AS_GEN", "AL_AIL_RUD_TRIM" };
        foreach (var step in C680FoTestData.Phases().SelectMany(p => p.Steps)
                     .Where(s => s.ActionType == FlowStepActionType.SetSwitchMultiple && s.SkipCondition != null && !readsResult.Contains(s.Id)))
        {
            var writes = step.MultiActions.GroupBy(m => m.EventName).ToDictionary(g => g.Key, g => (double)g.Last().TargetValue!.Value);
            var state = new C680FoStateEvaluator();
            state.ReadOverride = k => writes.TryGetValue(k, out double v) ? v : double.NaN;
            Assert.True(step.SkipCondition!(state), $"{step.Id}: every switch it writes is set, but its field does not read set");
            foreach (string key in writes.Keys)
            {
                state.ReadOverride = k => k == key ? 1 - writes[k] : writes.TryGetValue(k, out double v) ? v : double.NaN;
                Assert.False(step.SkipCondition!(state), $"{step.Id}: {key} is not set, but its field reads set");
            }
        }
    }

    [Fact]
    public void An_unread_aircraft_answers_unknown_never_a_pass()
    {
        var state = new C680FoStateEvaluator();
        state.Attach(Def);
        foreach (var f in typeof(C680FoStateEvaluator).GetFields().Where(f => f.IsLiteral && f.FieldType == typeof(string)))
            Assert.True(double.IsNaN(state.GetValue((string)f.GetRawConstantValue()!)), f.Name + " must be NaN before anything is read");
    }

    [Theory]
    [InlineData(C680FoProcedures.AfterLanding)]
    [InlineData(C680FoProcedures.Parking)]
    [InlineData(C680FoProcedures.Shutdown)]
    public void A_flow_that_cuts_power_or_engines_first_checks_the_ground_read_only_and_stops(string phaseId)
    {
        var first = C680FoTestData.Phases().Single(p => p.Id == phaseId).Steps[0];
        Assert.Equal(FlowStepActionType.WaitForCondition, first.ActionType);
        Assert.Equal(C680FoStateEvaluator.OnGroundField, first.ConditionFieldName);
        Assert.Equal(FlowStepFailurePolicy.Stop, first.FailurePolicy);
    }

    [Fact]
    public void Shutdown_waits_for_stopped_engines_before_it_writes_and_the_battery_tick_needs_the_aircraft_parked()
    {
        var shutdown = C680FoTestData.Phases().Single(p => p.Id == C680FoProcedures.Shutdown);
        int stopped = shutdown.Steps.FindIndex(s => s.ConditionFieldName == C680FoStateEvaluator.EnginesStoppedField);
        int firstWrite = shutdown.Steps.FindIndex(s => s.ActionType is FlowStepActionType.SetSwitch or FlowStepActionType.SetSwitchMultiple);
        Assert.True(stopped >= 0 && stopped < firstWrite);
        Assert.Equal(FlowStepFailurePolicy.Stop, shutdown.Steps[stopped].FailurePolicy);
        Assert.NotNull(shutdown.Items.Single(i => i.Id == "SD_BATT").LeaveAloneWhen);
    }

    [Fact]
    public void The_engine_cut_is_left_alone_off_the_ground_and_a_start_needs_the_batteries()
    {
        var phases = C680FoTestData.Phases();
        var runStop = phases.Single(p => p.Id == C680FoProcedures.Parking).Items.Single(i => i.Id == "PK_RUN_STOP");
        Assert.NotNull(runStop.LeaveAloneWhen);
        foreach (string id in new[] { C680FoProcedures.ApuStart, C680FoProcedures.BeforeEngineStart })
        {
            var first = phases.Single(p => p.Id == id).Steps[0];
            Assert.Equal(C680FoStateEvaluator.BattsOnField, first.ConditionFieldName);
            Assert.Equal(FlowStepFailurePolicy.Stop, first.FailurePolicy);
        }
    }

    [Theory]
    [InlineData(C680FoProcedures.AfterTakeoff, C680FoStateEvaluator.GearUpField)]
    [InlineData(C680FoProcedures.BeforeLanding, C680FoStateEvaluator.GearDownLockedField)]
    public void A_gear_line_is_backed_by_a_read_only_wait_as_the_flows_last_step(string phaseId, string field)
    {
        var last = C680FoTestData.Phases().Single(p => p.Id == phaseId).Steps[^1];
        Assert.Equal(FlowStepActionType.WaitForCondition, last.ActionType);
        Assert.Equal(field, last.ConditionFieldName);
        Assert.Equal(FlowStepFailurePolicy.Skip, last.FailurePolicy);
    }

    [Fact]
    public void The_apu_after_start_is_the_captains_and_the_yaw_damper_steps_follow_the_setting()
    {
        var afterStart = C680FoTestData.Phases().Single(p => p.Id == C680FoProcedures.AfterStart);
        Assert.Equal(FlowStepActionType.CaptainReminder, afterStart.Steps.Single(s => s.Id == "AS_APU").ActionType);
        Assert.DoesNotContain(afterStart.Steps, s => s.EventName == "C680_APU_KNOB");

        var state = new C680FoStateEvaluator();
        foreach (bool manage in new[] { true, false })
        {
            var yd = C680FoTestData.Phases(manage).SelectMany(p => p.Steps).Where(s => s.EventName == "C680_AP_YD").ToList();
            Assert.Equal(4, yd.Count);   // Taxi, Line Up, Before Takeoff, After Landing (After Start's autopilot test turns it back on)
            // Unread, the autopilot is not known off, so the step is left alone either way; the setting off always leaves it.
            Assert.All(yd, s => Assert.True(s.LeaveAloneWhen!(state)));
        }
    }

    [Fact]
    public void An_engine_start_is_its_own_rows_each_stopping_the_flow_and_its_waits_follow_the_starter()
    {
        var steps = C680FoTestData.Phases().Single(p => p.Id == C680FoProcedures.BeforeEngineStart).Steps;
        foreach (string side in new[] { "BS_L", "BS_R" })
        {
            var start = steps.Where(s => s.Id.StartsWith(side + "_", System.StringComparison.Ordinal)).ToList();
            Assert.Equal(new[] { side + "_STARTER", side + "_N2", side + "_RUN", side + "_IDLE" }, start.Select(s => s.Id));
            Assert.All(start, s => Assert.Equal(FlowStepFailurePolicy.Stop, s.FailurePolicy));
            Assert.Equal(side + "_STARTER", start[1].RunOnlyIfStepSent);
            Assert.True(C680FoActionExecutor.Starters.ContainsKey(start[0].EventName!));
        }
        // Left first, and the holding brake is confirmed before either starter turns.
        Assert.True(steps.FindIndex(s => s.Id == "BS_PARK_HOLDING") < steps.FindIndex(s => s.Id == "BS_L_STARTER"));
        Assert.True(steps.FindIndex(s => s.Id == "BS_L_IDLE") < steps.FindIndex(s => s.Id == "BS_R_STARTER"));
    }

    [Fact]
    public void The_takeoff_trims_are_set_right_after_the_load_they_depend_on()
    {
        var phases = C680FoTestData.Phases();
        Assert.DoesNotContain(phases.Single(p => p.Id == C680FoProcedures.Preparation).Steps, s => s.Id.EndsWith("_TRIMS", System.StringComparison.Ordinal));
        var steps = phases.Single(p => p.Id == C680FoProcedures.ApuStart).Steps;
        int load = steps.FindIndex(s => s.Id == "AP_LOAD");
        Assert.True(load >= 0);
        var trims = steps[load + 1];
        Assert.Equal("AP_TRIMS", trims.Id);
        Assert.Equal(FlowStepActionType.CaptainReminder, trims.ActionType);
        // Still the card's Preparation lines.
        Assert.All(trims.AlsoCompletesChecklistItemIds, id => Assert.StartsWith(C680FoReadback.ReadbackId(C680FoProcedures.Preparation) + ":", id));
        Assert.Equal(2, trims.AlsoCompletesChecklistItemIds.Count);
    }

    [Fact]
    public void A_cold_parking_brake_gets_the_aux_pump_on_a_bounded_wait_and_the_pump_off_before_the_holding_guard()
    {
        var steps = C680FoTestData.Phases().Single(p => p.Id == C680FoProcedures.BeforeEngineStart).Steps;
        int guard = steps.FindIndex(s => s.Id == "BS_PARK_HOLDING");
        Assert.Equal(new[] { "BS_AUX_HYD_ON", "BS_AUX_HYD_BRAKE", "BS_AUX_HYD_OFF", "BS_PARK_HOLDING" }, steps.Skip(guard - 3).Take(4).Select(s => s.Id));
        var (on, wait, off) = (steps[guard - 3], steps[guard - 2], steps[guard - 1]);

        Assert.Equal(C680FoActionExecutor.AuxPumpKey, on.EventName);
        Assert.Equal(C680FoActionExecutor.AuxPumpKey, off.EventName);
        // Flow-only: no action line could switch the pump on with nothing to switch it off.
        Assert.All(C680FoTestData.Phases().SelectMany(p => p.Items), i => Assert.NotEqual(on.Id, i.Id));
        // Unread: never switched on blind (FO-20's silent skip).
        Assert.Null(on.TargetValueProvider!(new C680FoStateEvaluator()));
        // The wait and the off follow only a pump this run switched on; the pump runs well under its two minutes.
        Assert.Equal(on.Id, wait.RunOnlyIfStepSent);
        Assert.Equal(on.Id, off.RunOnlyIfStepSent);
        Assert.Equal(0, off.TargetValueProvider!(new C680FoStateEvaluator()));
        Assert.Equal(FlowStepFailurePolicy.Skip, wait.FailurePolicy);
        Assert.True(wait.TimeoutSeconds == C680FoProcedures.AuxPumpBrakeWaitSeconds && C680FoProcedures.AuxPumpBrakeWaitSeconds <= 60);
        // A brake set without the toe brakes never holds on pressure (2026-12-13): the Captain is asked to set it again,
        // well before the wait ends, and the wait goes on.
        Assert.Equal("Parking brake not holding. Hold the toe brakes and set it again.", wait.CaptainPromptText);
        Assert.Equal(C680FoProcedures.ParkBrakePromptSeconds, wait.CaptainPromptAfterSeconds);
        Assert.True(wait.CaptainPromptAfterSeconds is > 0 and <= 15 && wait.TimeoutSeconds - wait.CaptainPromptAfterSeconds >= 30);
    }

    [Theory]
    [InlineData(0, 0, true)]          // released, pump off: on
    [InlineData(0, double.NaN, true)] // released, pump unread: the write is gated on the switch itself
    [InlineData(1, 0, false)]         // already holding: nothing added
    [InlineData(0, 1, false)]         // the pilot's pump: left to the pilot
    [InlineData(double.NaN, 0, false)]// unread brake: never blind
    public void The_aux_pump_goes_on_only_for_a_brake_read_released(double brake, double pump, bool needed)
        => Assert.Equal(needed, C680FoProcedures.AuxPumpNeeded(brake, pump));

    [Fact]
    public void Approach_reminds_the_minimums_before_the_altimeters_until_the_pfd_reads_them_set()
    {
        var steps = C680FoTestData.Phases().Single(p => p.Id == C680FoProcedures.Approach).Steps;
        var minimums = steps.Single(s => s.Id == "AR_MINIMUMS");
        Assert.Equal(FlowStepActionType.CaptainReminder, minimums.ActionType);
        // Before the altimeters, as the full list orders them.
        Assert.True(steps.IndexOf(minimums) < steps.FindIndex(s => s.Id == "AR_ALTIMETERS"));
        // Unread, the reminder speaks.
        var state = new C680FoStateEvaluator();
        state.Attach(Def);
        Assert.False(minimums.SkipCondition!(state));
        // OnRequest, so the window polls it while the flow waits on it.
        Assert.Contains(SkywardC680Definition.MinimumsModeKey, state.OnRequestPollFields);
    }

    [Theory]
    [InlineData(double.NaN, double.NaN)]   // unread: unknown, never a pass
    [InlineData(0, 0)]                     // Off (the 2026-12-10 flight): no minimums to call
    [InlineData(1, 1)]                     // baro
    [InlineData(2, 1)]                     // radio
    public void The_minimums_read_set_for_baro_or_radio(double mode, double set)
        => Assert.Equal(set, C680FoStateEvaluator.MinimumsSet(mode));

    [Fact]
    public void The_stabilizer_set_after_landing_lands_inside_the_takeoff_band()
        => Assert.True(C680Trim.StabilizerInBand(C680FoProcedures.StabTakeoffDegrees));

    [Fact]
    public void The_idle_timer_counts_two_minutes_from_idle_and_restarts_off_idle()
    {
        var timer = new C680IdleTimer();
        Assert.True(double.IsNaN(timer.Cooled(0)));
        timer.Feed(null, 0);
        Assert.True(double.IsNaN(timer.Cooled(0)));
        timer.Feed(true, 1_000);
        Assert.Equal(0, timer.Cooled(1_000 + C680IdleTimer.CoolSeconds * 1000L - 1));
        Assert.Equal(1, timer.Cooled(1_000 + C680IdleTimer.CoolSeconds * 1000L));
        timer.Feed(false, 200_000);
        timer.Feed(true, 210_000);
        Assert.Equal(0, timer.Cooled(300_000));
        Assert.Equal(1, timer.Cooled(210_000 + C680IdleTimer.CoolSeconds * 1000L));
    }

    [Fact]
    public void The_readback_is_the_files_own_checklists_and_follows_each_phase()
    {
        var groups = C680FoTestData.StandInGroups();
        var phases = C680FoTestData.Phases();
        Assert.Equal(phases.Count * 2, groups.Count);
        for (int i = 0; i < phases.Count; i++)
        {
            Assert.Equal(phases[i].Id, groups[2 * i].Id);
            Assert.Equal(phases[i].Id + "_CL", groups[2 * i + 1].Id);
            // FO-3: a read-back line carries no action.
            Assert.All(groups[2 * i + 1].Items, item => Assert.Null(item.CheckAction));
        }
    }

    [Fact]
    public void With_no_package_the_action_groups_stand_alone()
    {
        var groups = C680FoChecklistDefinitions.Build(() => true, null);
        Assert.Equal(C680FoTestData.Phases().Select(p => p.Id), groups.Select(g => g.Id));
    }

    [Fact]
    public void Every_link_names_a_line_of_the_installed_aircrafts_checklists_when_the_package_is_here()
    {
        var pages = C680ChecklistFile.LoadShortNormal();
        if (pages == null) return;   // no package on this machine (CI): nothing to compare against

        var lines = C680FoReadback.Build(pages, new Dictionary<string, (string, System.Func<double, bool>)>())
            .SelectMany(g => g.Items).Select(i => i.Id).ToHashSet();
        var missing = C680FoTestData.Phases().SelectMany(p => p.Steps.SelectMany(s => s.AlsoCompletesChecklistItemIds.Select(id => $"{s.Id} -> {id}")))
            .Where(link => !lines.Contains(link.Split(" -> ")[1])).ToList();
        Assert.True(missing.Count == 0, "links to lines the aircraft's file does not have:\n" + string.Join("\n", missing));

        // And every phase has its checklist in the file.
        var titles = pages.Select(p => C680FoReadback.GroupId(p.Title)).ToHashSet();
        Assert.All(C680FoTestData.Phases(), p => Assert.Contains(p.Id, titles));
    }
}
