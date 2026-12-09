using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Aircraft.Citation680;
using MSFSBlindAssist.FirstOfficer.Models;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.FirstOfficer.C680;

/// <summary>
/// Drives the Citation Sovereign+ for the First Officer. Every control goes through
/// <see cref="SkywardC680Definition.HandleUIVariableSet"/>, the panels' own write path, which builds each write
/// in <c>C680Commands</c> for the running simulator ([C680-1]): the First Officer can never write a control a
/// different way from the panel. A key the definition does not claim is refused, never written blind.
///
/// The step's narration is the one voice: the definition's own confirmation of a write is muted for the write
/// (<see cref="ScreenReaderAnnouncer.OwnerMute"/>) and the row's change is marked as the app's own echo
/// (<see cref="SkywardC680Definition.UiEchoMark"/>), as a panel pick is. A refusal the label cannot carry (the
/// gear handle held down by the aircraft) and a held test's own result speak (<see cref="SpeakingKeys"/>).
///
/// No step is a hidden sequence: an engine start, the APU start and the standby power test are flow steps of
/// their own, each write one control and each wait a read-only check (<see cref="C680FoProcedures"/>). What the
/// executor keeps is the engine start's abort ([FOC-6]): a starter it pressed is tracked until that engine runs,
/// and a flow stopped or a window closed before then puts the start back.
///
/// A single gate and 200 ms pacing serialize every dispatch.
/// </summary>
public sealed class C680FoActionExecutor : IFoActionExecutor
{
    private const int WriteSpacingMs = 200;

    /// <summary>The keys whose write is let speak: a refusal or a result the step label cannot carry.</summary>
    public static readonly IReadOnlySet<string> SpeakingKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "C680_GEAR", "C680_CVR_TEST",
    };

    /// <summary>The starter buttons, by engine (1 left, 2 right): a press of one starts tracking that engine's start.</summary>
    public static readonly IReadOnlyDictionary<string, int> Starters = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["C680_STARTER_L"] = 1, ["C680_STARTER_R"] = 2,
    };

    private readonly SemaphoreSlim _gate = new(1, 1);
    private SimConnectManager? _sc;
    private SkywardC680Definition? _def;
    private ScreenReaderAnnouncer? _announcer;
    private C680FoStateEvaluator? _state;
    private DateTime _lastWriteUtc = DateTime.MinValue;
    // The engine whose start this executor began (1 or 2) and that has not been seen running, so a stopped flow
    // puts it back; 0 when none is.
    private int _startingEngine;

    public void SetSimConnect(SimConnectManager? sc) => _sc = sc;
    public void SetDefinition(SkywardC680Definition def) => _def = def;
    // The REAL app announcer: ScreenReaderAnnouncer initialises the screen reader and must never be constructed twice.
    public void SetAnnouncer(ScreenReaderAnnouncer a) => _announcer = a;
    public void SetState(C680FoStateEvaluator state) => _state = state;

    public bool IsAvailable => _sc is { IsConnected: true } && _def != null && _announcer != null;

    public async Task WaitForDispatchDrainAsync()
    {
        await _gate.WaitAsync();
        _gate.Release();
    }

    public Task<bool> ExecuteStepAsync(IFlowStepDispatch step) => ExecuteStepAsync(step, CancellationToken.None);

    /// <summary>Every step is one write, or one write per control; none waits.</summary>
    public async Task<bool> ExecuteStepAsync(IFlowStepDispatch step, CancellationToken stop)
    {
        switch (step.ActionType)
        {
            case FlowStepActionType.SetSwitch:
                if (step.EventName == null) return false;
                return await DispatchAsync(step.EventName, step.TargetValue);

            case FlowStepActionType.SetSwitchMultiple:
                await _gate.WaitAsync();
                try
                {
                    bool ok = true;
                    foreach (var (ev, tv) in step.MultiActions)
                        ok &= await DispatchCoreAsync(ev, tv);
                    return ok;
                }
                finally { _gate.Release(); }

            default:
                return false;
        }
    }

    /// <summary>A flow stopped inside an engine start (a Stop, or a start step that failed): the start is put back
    /// (the starter disengaged, RUN/STOP at Stop), as the list's abort lines say.</summary>
    public Task OnFlowStoppedAsync()
    {
        AbortStart();
        return Task.CompletedTask;
    }

    /// <summary>The window is closing: a start in progress is put back now, while the sim still listens.</summary>
    public void ReleaseHeldPresses() => AbortStart();

    // An engine whose start this executor began and that does not yet run is put back. One that runs is only
    // forgotten: nothing of a running engine is ever written here.
    private void AbortStart()
    {
        int engine = Interlocked.Exchange(ref _startingEngine, 0);
        if (engine == 0 || _sc is not { IsConnected: true } sc || _def == null || _announcer == null) return;
        string running = engine == 1 ? C680FoStateEvaluator.LeftRunningField : C680FoStateEvaluator.RightRunningField;
        if (_state?.GetValue(running) > 0.5) return;
        Apply(sc, "C680_STARTER_DISENG", 1);
        Apply(sc, engine == 1 ? "C680_RUN_L" : "C680_RUN_R", 0);
        _announcer.Announce($"{(engine == 1 ? "Left" : "Right")} engine start abandoned.");
    }

    // ---- public writes used by the checklist ticks and the monitors ----

    /// <summary>Write one control by its definition key (a checklist tick, an automation).</summary>
    public Task<bool> Set(string varKey, int value) => DispatchAsync(varKey, value);

    private async Task<bool> DispatchAsync(string name, int? target)
    {
        await _gate.WaitAsync();
        try { return await DispatchCoreAsync(name, target); }
        finally { _gate.Release(); }
    }

    // Must be called inside _gate.
    private async Task<bool> DispatchCoreAsync(string name, int? target)
    {
        if (!IsAvailable) return false;
        await PaceAsync();
        // Again after the pacing wait: a closed window or a disconnect detaches the executor meanwhile.
        var sc = _sc;
        if (sc is not { IsConnected: true } || _def == null) return false;

        int value = target ?? 1;
        bool ok = Apply(sc, name, value);
        // A starter pressed: its engine is tracked until it runs, so a stop before then puts the start back (FOC-6).
        if (ok && value > 0 && Starters.TryGetValue(name, out int engine))
            Interlocked.Exchange(ref _startingEngine, engine);
        _lastWriteUtc = DateTime.UtcNow;
        return ok;
    }

    /// <summary>
    /// One control through the definition's own write, its speech muted and its echo marked. False when the
    /// definition does not claim the key: the First Officer never guesses a transport.
    /// </summary>
    private bool Apply(SimConnectManager sc, string varKey, double value)
    {
        var def = _def!;
        var announcer = _announcer!;
        if (!def.GetVariables().TryGetValue(varKey, out var varDef))
        {
            Log.Warn("FO", $"C680 First Officer: {varKey} is not a C680 variable; nothing written");
            return false;
        }

        def.UiEchoMark?.Invoke(def.SimKey(varKey), value);
        bool prior = announcer.OwnerMute;
        if (!SpeakingKeys.Contains(varKey)) announcer.OwnerMute = true;
        try
        {
            bool claimed = def.HandleUIVariableSet(varKey, value, varDef, sc, announcer);
            if (!claimed) Log.Warn("FO", $"C680 First Officer: the definition does not write {varKey}; nothing written");
            return claimed;
        }
        finally { announcer.OwnerMute = prior; }
    }

    private async Task PaceAsync()
    {
        var since = DateTime.UtcNow - _lastWriteUtc;
        var gap = TimeSpan.FromMilliseconds(WriteSpacingMs);
        if (since < gap) await Task.Delay(gap - since);
    }
}
