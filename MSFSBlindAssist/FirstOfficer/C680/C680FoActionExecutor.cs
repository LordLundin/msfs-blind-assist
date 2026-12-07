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
/// Pseudo-keys for the composites no single control is:
/// <list type="bullet">
/// <item><see cref="StartEngineKey"/> (1 left, 2 right): the starter, RUN at <see cref="RunAtN2"/> percent N2,
/// then the wait for the starter to drop out with the engine burning; the list's abort conditions end it with
/// the start put back.</item>
/// <item><see cref="ApuStartKey"/>: the APU knob to On, then Start, then the wait for the APU's RPM.</item>
/// <item><see cref="StandbyTestKey"/>: STBY PWR held in Test (the definition's three-second hold), then On.</item>
/// </list>
/// A single gate and 200 ms pacing serialize every dispatch.
/// </summary>
public sealed class C680FoActionExecutor : IFoActionExecutor
{
    private const int WriteSpacingMs = 200;
    private const int PollMs = 250;

    public const string StartEngineKey = "FO_START_ENGINE";
    public const string ApuStartKey = "FO_APU_START";
    public const string StandbyTestKey = "FO_STBY_TEST";

    /// <summary>Every pseudo-key the dispatch answers itself.</summary>
    public static readonly IReadOnlyList<string> PseudoKeys = new[] { StartEngineKey, ApuStartKey, StandbyTestKey };

    /// <summary>The keys whose write is let speak: a refusal or a result the step label cannot carry.</summary>
    public static readonly IReadOnlySet<string> SpeakingKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "C680_GEAR", "C680_CVR_TEST",
    };

    /// <summary>"ENGINE RUN/STOP Button (N2 ≥ 9%): RUN", the aircraft's Starting Engines list.</summary>
    public const double RunAtN2 = 9;
    /// <summary>How long the starter may take to reach <see cref="RunAtN2"/> before the start is given up.</summary>
    public const int StarterSpinUpSeconds = 40;
    /// <summary>"Abort start if stabilized idle is not achieved within 90 seconds of engine light up", with a
    /// margin for the light-up itself (15 seconds in the same list).</summary>
    public const int IdleSeconds = 105;
    /// <summary>The APU knob rests at On this long before Start: its fire light flashes and its readings appear.</summary>
    public const int ApuOnSettleMs = 3000;
    /// <summary>How long the APU may take to reach its running RPM.</summary>
    public const int ApuStartSeconds = 90;
    /// <summary>The definition holds STBY PWR in Test for three seconds and lets it spring to Off; this waits past it.</summary>
    public const int StandbyTestMs = 4000;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private SimConnectManager? _sc;
    private SkywardC680Definition? _def;
    private ScreenReaderAnnouncer? _announcer;
    private C680FoStateEvaluator? _state;
    private DateTime _lastWriteUtc = DateTime.MinValue;
    // The engine whose start is in progress (1 or 2), so a stopped flow puts it back; 0 when none is.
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

    /// <summary>An engine start and an APU start end early on the flow's Stop; every other step is atomic.</summary>
    public async Task<bool> ExecuteStepAsync(IFlowStepDispatch step, CancellationToken stop)
    {
        switch (step.ActionType)
        {
            case FlowStepActionType.SetSwitch:
                if (step.EventName == null) return false;
                return await DispatchAsync(step.EventName, step.TargetValue, stop);

            case FlowStepActionType.SetSwitchMultiple:
                await _gate.WaitAsync();
                try
                {
                    bool ok = true;
                    foreach (var (ev, tv) in step.MultiActions)
                        ok &= await DispatchCoreAsync(ev, tv, stop);
                    return ok;
                }
                finally { _gate.Release(); }

            default:
                return false;
        }
    }

    /// <summary>A flow stopped inside an engine start: the start is put back (the starter disengaged, RUN/STOP at
    /// Stop), as the list's abort lines say.</summary>
    public Task OnFlowStoppedAsync()
    {
        AbortStart();
        return Task.CompletedTask;
    }

    /// <summary>The window is closing: a start in progress is put back now, while the sim still listens.</summary>
    public void ReleaseHeldPresses() => AbortStart();

    private void AbortStart()
    {
        int engine = Interlocked.Exchange(ref _startingEngine, 0);
        if (engine == 0 || _sc is not { IsConnected: true } sc || _def == null || _announcer == null) return;
        Apply(sc, "C680_STARTER_DISENG", 1);
        Apply(sc, engine == 1 ? "C680_RUN_L" : "C680_RUN_R", 0);
    }

    // ---- public writes used by the checklist ticks and the monitors ----

    /// <summary>Write one control by its definition key (a checklist tick, an automation).</summary>
    public Task<bool> Set(string varKey, int value) => DispatchAsync(varKey, value, CancellationToken.None);

    private async Task<bool> DispatchAsync(string name, int? target, CancellationToken stop)
    {
        await _gate.WaitAsync();
        try { return await DispatchCoreAsync(name, target, stop); }
        finally { _gate.Release(); }
    }

    // Must be called inside _gate.
    private async Task<bool> DispatchCoreAsync(string name, int? target, CancellationToken stop)
    {
        if (!IsAvailable) return false;
        await PaceAsync();
        // Again after the pacing wait: a closed window or a disconnect detaches the executor meanwhile.
        var sc = _sc;
        if (sc is not { IsConnected: true } || _def == null) return false;

        bool ok = name switch
        {
            StartEngineKey => await StartEngineAsync(sc, target ?? 1, stop),
            ApuStartKey => await StartApuAsync(sc, stop),
            StandbyTestKey => await StandbyTestAsync(sc, stop),
            _ => Apply(sc, name, target ?? 1),
        };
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

    // ---- the composites ----

    /// <summary>
    /// One engine's start as the aircraft's Starting Engines list has it: the starter, RUN at
    /// <see cref="RunAtN2"/> percent N2, then the wait until the engine burns with the starter dropped out.
    /// A start that does not get there is put back and reported; true only for a running engine.
    /// </summary>
    private async Task<bool> StartEngineAsync(SimConnectManager sc, int engine, CancellationToken stop)
    {
        var state = _state;
        if (state == null || engine is not (1 or 2)) return false;
        bool left = engine == 1;
        string side = left ? "Left" : "Right";
        string n2Field = left ? C680FoStateEvaluator.LeftN2Field : C680FoStateEvaluator.RightN2Field;
        string runningField = left ? C680FoStateEvaluator.LeftRunningField : C680FoStateEvaluator.RightRunningField;

        _startingEngine = engine;
        bool running = false;
        try
        {
            if (!Apply(sc, left ? "C680_STARTER_L" : "C680_STARTER_R", 1)) return false;
            if (!await WaitForAsync(sc, () => state.GetValue(n2Field) >= RunAtN2, StarterSpinUpSeconds, stop))
            {
                if (!stop.IsCancellationRequested)
                    _announcer?.Announce(FormattableString.Invariant($"{side} engine: N2 did not reach {RunAtN2:0} percent. Start abandoned."));
                return false;
            }
            if (!Apply(sc, left ? "C680_RUN_L" : "C680_RUN_R", 1)) return false;
            running = await WaitForAsync(sc, () => state.GetValue(runningField) > 0.5, IdleSeconds, stop);
            if (!running && !stop.IsCancellationRequested)
                _announcer?.Announce($"{side} engine: no stabilized idle. Start abandoned.");
            return running;
        }
        finally
        {
            if (running) Interlocked.Exchange(ref _startingEngine, 0);
            else AbortStart();
            _lastWriteUtc = DateTime.UtcNow;
        }
    }

    /// <summary>The APU knob to On, a pause, Start (the knob springs back to On), then the wait for its RPM.</summary>
    private async Task<bool> StartApuAsync(SimConnectManager sc, CancellationToken stop)
    {
        var state = _state;
        if (state == null) return false;
        if (!Apply(sc, "C680_APU_KNOB", 1)) return false;
        try { await Task.Delay(ApuOnSettleMs, stop); }
        catch (OperationCanceledException) { return false; }
        if (!sc.IsConnected || !Apply(sc, "C680_APU_KNOB", 2)) return false;
        bool running = await WaitForAsync(sc, () => state.GetValue(C680FoStateEvaluator.ApuRunningField) > 0.5, ApuStartSeconds, stop);
        if (!running && !stop.IsCancellationRequested) _announcer?.Announce("APU did not reach its running speed.");
        _lastWriteUtc = DateTime.UtcNow;
        return running;
    }

    /// <summary>STBY PWR to Test (the definition holds it three seconds and lets it spring to Off), then On.</summary>
    private async Task<bool> StandbyTestAsync(SimConnectManager sc, CancellationToken stop)
    {
        if (!Apply(sc, "C680_STBY_PWR", 2)) return false;
        try { await Task.Delay(StandbyTestMs, stop); }
        catch (OperationCanceledException) { return false; }
        bool ok = sc.IsConnected && Apply(sc, "C680_STBY_PWR", 0);
        _lastWriteUtc = DateTime.UtcNow;
        return ok;
    }

    private static async Task<bool> WaitForAsync(SimConnectManager sc, Func<bool> holds, int seconds, CancellationToken stop)
    {
        long deadline = Environment.TickCount64 + seconds * 1000L;
        while (Environment.TickCount64 < deadline && !stop.IsCancellationRequested && sc.IsConnected)
        {
            if (holds()) return true;
            await Task.Delay(PollMs);
        }
        return false;
    }

    private async Task PaceAsync()
    {
        var since = DateTime.UtcNow - _lastWriteUtc;
        var gap = TimeSpan.FromMilliseconds(WriteSpacingMs);
        if (since < gap) await Task.Delay(gap - since);
    }
}
