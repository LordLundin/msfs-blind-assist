using MSFSBlindAssist.FirstOfficer.Models;

namespace MSFSBlindAssist.FirstOfficer.C680;

using Step = FlowStep<C680FoStateEvaluator>;
using Item = ChecklistItem<C680FoActionExecutor, C680FoStateEvaluator>;
using Flow = FlowDefinition<C680FoStateEvaluator>;
using Group = ChecklistGroup<C680FoActionExecutor, C680FoStateEvaluator>;

/// <summary>
/// One Citation Sovereign+ phase, built ONCE into both of its halves: the flow the First Officer runs and the
/// action checklist that mirrors it (the DA40 profile's shape). Every write step is its own action line, whose
/// tick fires the same write and whose auto-detect condition is the step's own "Already set" condition; every
/// Captain step is a Captain line, in its place in the order; a wait or a read-only check has no action line
/// and completes the read-back lines it confirms. Built together, the two cannot drift apart (FO-7).
///
/// A step's read-back links (<c>cl</c>) name the lines of the aircraft's own short checklist it delivers
/// (<see cref="C680FoReadback.LineId"/>); FlowManager marks them, and keeps them out of the latch when the step
/// is skipped (FO-6). A linked line whose step reads a state detects on that state too (<see cref="Detects"/>).
/// </summary>
internal sealed class C680FoPhase
{
    public C680FoPhase(string id, string name, string description)
    {
        Id = id;
        Name = name;
        Description = description;
    }

    public string Id { get; }
    public string Name { get; }
    public string Description { get; }

    public List<Step> Steps { get; } = new();
    public List<Item> Items { get; } = new();

    /// <summary>Read-back line id → the state that says it is done, from the step that delivers it.</summary>
    public Dictionary<string, (string Field, Func<double, bool> Holds)> Detects { get; } = new(StringComparer.Ordinal);

    public Flow ToFlow() => new() { Id = Id, Name = Name, Description = Description, Steps = Steps };

    public Group ToGroup() => new() { Id = Id, Name = Name, Items = Items };

    // -----------------------------------------------------------------------
    // Builders
    // -----------------------------------------------------------------------

    /// <summary>A switch the First Officer sets: "Already set" and the action line both read
    /// <paramref name="field"/> through <paramref name="isSet"/>.</summary>
    public C680FoPhase Set(string id, string label, string key, int value, string field, Func<double, bool> isSet,
        params string[] cl)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitch,
            EventName = key, TargetValue = value,
            SkipCondition = s => isSet(s.GetValue(field)),
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id, cl, field, isSet));
        Items.Add(Auto(id, label, field, isSet, (e, _) => e.Set(key, value)));
        return this;
    }

    /// <summary>A switch set to the value its own key reads: the common case.</summary>
    public C680FoPhase Set(string id, string label, string key, int value, params string[] cl)
        => Set(id, label, key, value, key, v => Math.Abs(v - value) < 0.5, cl);

    /// <summary>Several switches set by one step (both landing lights), detected on one field.</summary>
    public C680FoPhase Multi(string id, string label, (string Key, int Value)[] writes, string field,
        Func<double, bool> isSet, params string[] cl)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitchMultiple,
            MultiActions = writes.Select(w => (w.Key, (int?)w.Value)).ToList(),
            SkipCondition = s => isSet(s.GetValue(field)),
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id, cl, field, isSet));
        Items.Add(Auto(id, label, field, isSet, async (e, _) =>
        {
            foreach (var (key, value) in writes) await e.Set(key, value);
        }));
        return this;
    }

    /// <summary>
    /// A press, or a control whose "Already set" reads another field (a starter, done once the engine runs), or a
    /// press with no "Already set". With <paramref name="field"/> its line is detected there; without one the
    /// line is a plain action the pilot ticks to run it.
    /// </summary>
    public C680FoPhase Run(string id, string label, string key, int value, string? field = null,
        Func<double, bool>? isSet = null, params string[] cl)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitch,
            EventName = key, TargetValue = value,
            SkipCondition = field != null && isSet != null ? s => isSet(s.GetValue(field)) : null,
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id, cl, field, isSet));
        Items.Add(field != null && isSet != null
            ? Auto(id, label, field, isSet, (e, _) => e.Set(key, value))
            : Action(id, label, (e, _) => e.Set(key, value)));
        return this;
    }

    /// <summary>Writes sent one after the other with no "Already set" (the seat belt sign recycled off, then
    /// on): the movement is the point. Its line is a plain action the pilot ticks to run it.</summary>
    public C680FoPhase Sequence(string id, string label, (string Key, int Value)[] writes, params string[] cl)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitchMultiple,
            MultiActions = writes.Select(w => (w.Key, (int?)w.Value)).ToList(),
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, id, cl, null, null));
        Items.Add(Action(id, label, async (e, _) =>
        {
            foreach (var (key, value) in writes) await e.Set(key, value);
        }));
        return this;
    }

    /// <summary>
    /// A flow-only write made only when <paramref name="when"/> reads true as the step comes up; otherwise a SILENT
    /// skip (FO-20's null target): nothing sent, nothing said. For a control the flow switches on and back off within
    /// the same run (the aux hydraulic pump for a cold parking brake): it has no action line, because a tick could
    /// switch it on with nothing to switch it off again.
    /// </summary>
    public C680FoPhase SetWhen(string id, string label, string key, int value, Func<C680FoStateEvaluator, bool> when)
    {
        Steps.Add(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.SetSwitch,
            EventName = key, TargetValue = value,
            TargetValueProvider = s => when(s) ? value : null,
            FailurePolicy = FlowStepFailurePolicy.Skip,
        });
        return this;
    }

    /// <summary>A read-only check: waits for <paramref name="field"/>, never writes, skipped on a timeout. It
    /// has no action line of its own; it completes the read-back lines it confirms.</summary>
    public C680FoPhase Check(string id, string label, string field, Func<double, bool> holds, int timeoutSeconds,
        params string[] cl)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.WaitForCondition,
            ConditionFieldName = field,
            Condition = holds,
            TimeoutSeconds = timeoutSeconds,
            FailurePolicy = FlowStepFailurePolicy.Skip,
        }, null, cl, field, holds));
        return this;
    }

    /// <summary>A fixed wait (the batteries' 30 seconds after STOP). Flow-only.</summary>
    public C680FoPhase Wait(string id, string label, int seconds)
    {
        Steps.Add(new Step
        {
            Id = id, Label = label,
            ActionType = FlowStepActionType.WaitSeconds,
            WaitSeconds = seconds,
        });
        return this;
    }

    /// <summary>A Captain item: spoken in its place in the order, never written; "Already set" when
    /// <paramref name="done"/> reads true (the throttles already at idle).</summary>
    public C680FoPhase Captain(string id, string text, Func<C680FoStateEvaluator, bool>? done = null,
        params string[] cl)
    {
        Steps.Add(Link(new Step
        {
            Id = id, Label = text,
            ActionType = FlowStepActionType.CaptainReminder,
            ReminderText = text,
            SkipCondition = done,
        }, id, cl, null, null));
        Items.Add(new Item
        {
            Id = id, GroupId = Id, Label = text,
            Type = ChecklistItemType.CaptainReminder,
            ManualCompletionAllowed = true,
            ReminderText = text,
        });
        return this;
    }

    // -----------------------------------------------------------------------
    // Modifiers, applied to the step and line just added
    // -----------------------------------------------------------------------

    /// <summary>The last step (and its line) must not be performed in this state: nothing is sent,
    /// <paramref name="text"/> is spoken, its lines stay open (FlowStep.LeaveAloneWhen).</summary>
    public C680FoPhase LeaveAlone(Func<C680FoStateEvaluator, bool> when, string text)
    {
        var step = Steps[^1];
        step.LeaveAloneWhen = when;
        step.LeaveAloneText = text;
        if (Items.Count > 0 && Items[^1].Id == step.Id)
        {
            Items[^1].LeaveAloneWhen = when;
            Items[^1].LeaveAloneText = text;
        }
        return this;
    }

    /// <summary>The last step builds on <paramref name="stepId"/>: skipped, saying <paramref name="text"/>,
    /// when that one was skipped this run (FlowStep.RequiresStepId).</summary>
    public C680FoPhase Requires(string stepId, string text)
    {
        Steps[^1].RequiresStepId = stepId;
        Steps[^1].RequiresStepSkipText = text;
        return this;
    }

    /// <summary>The last step (a wait on what an earlier write sets going) runs only when <paramref name="stepId"/>
    /// was sent this run; otherwise it passes silently (FlowStep.RunOnlyIfStepSent).</summary>
    public C680FoPhase RunOnlyIfSent(string stepId)
    {
        Steps[^1].RunOnlyIfStepSent = stepId;
        return this;
    }

    /// <summary>The last step (a wait) asks the Captain for <paramref name="text"/> once, when its condition has not
    /// come by <paramref name="afterSeconds"/>, and goes on waiting (FlowStep.CaptainPromptText).</summary>
    public C680FoPhase CaptainPrompt(int afterSeconds, string text)
    {
        Steps[^1].CaptainPromptAfterSeconds = afterSeconds;
        Steps[^1].CaptainPromptText = text;
        return this;
    }

    /// <summary>A failure of the last step stops the flow (an engine did not start, a guard does not hold).</summary>
    public C680FoPhase StopOnFailure()
    {
        Steps[^1].FailurePolicy = FlowStepFailurePolicy.Stop;
        return this;
    }

    // -----------------------------------------------------------------------

    private Step Link(Step step, string? actionLine, string[] cl, string? field, Func<double, bool>? holds)
    {
        step.CompletesChecklistItemId = actionLine;
        step.AlsoCompletesChecklistItemIds = cl;
        if (field != null && holds != null)
            foreach (string line in cl) Detects[line] = (field, holds);
        return step;
    }

    private Item Auto(string id, string label, string field, Func<double, bool> isSet,
        Func<C680FoActionExecutor, C680FoStateEvaluator, Task> action) => new()
    {
        Id = id, GroupId = Id, Label = label,
        Type = ChecklistItemType.AutoDetectable,
        AutoCompleteAllowed = true,
        ManualCompletionAllowed = true,
        StateFieldName = field,
        StateCondition = isSet,
        RevertBehavior = RevertBehavior.RevertToState,
        CheckAction = action,
    };

    private Item Action(string id, string label, Func<C680FoActionExecutor, C680FoStateEvaluator, Task> action) => new()
    {
        Id = id, GroupId = Id, Label = label,
        Type = ChecklistItemType.Actionable,
        ManualCompletionAllowed = true,
        CheckAction = action,
    };
}
