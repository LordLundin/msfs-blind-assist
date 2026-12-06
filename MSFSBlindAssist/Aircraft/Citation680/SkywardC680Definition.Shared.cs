using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The constructors every C680 panel is built from, plus the cache plumbing. A readout hotkey
/// can only read what is in the batch cache, keyed by MSFSBA variable KEY; batch membership is
/// Continuous AND IsAnnounced, so a cached readout is announced-then-silenced through
/// SilentCachedReadouts, never IsAnnounced = false (which would drop it out of the batch).
/// </summary>
public partial class SkywardC680Definition
{
    // A combo, switch, slider or status row takes no help text: MainForm reads HelpText on buttons only ([DA40S-6]).
    // What such a row needs said is in its name, or in the hotkey guide's PANEL NOTES (Skyward_C680_Hotkeys.txt).

    /// <summary>Vendor push button / switch: L:&lt;lvar&gt; 0/1, written directly. Continuous + announced.</summary>
    private static void AddSwitch(Dictionary<string, SimVarDefinition> v, string key, string lvar,
        string display, string off = "Off", string on = "On")
        => v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = off, [1] = on }
        };

    /// <summary>Multi-position selector over an L:var 0..N-1, in the vendor's position words.</summary>
    private static void AddSelector(Dictionary<string, SimVarDefinition> v, string key, string lvar,
        string display, string[] positions)
    {
        var desc = new Dictionary<double, string>();
        for (int i = 0; i < positions.Length; i++) desc[i] = positions[i];
        v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = desc
        };
    }

    /// <summary>0-100 knob over an L:var. Silent — a knob moves continuously.</summary>
    private static void AddKnob(Dictionary<string, SimVarDefinition> v, string key, string lvar, string display, double max = 100)
        => v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false,
            RenderAsSlider = true, SliderMin = 0, SliderMax = max
        };

    /// <summary>Stock SimVar-backed switch, written by the router with a conditional toggle.</summary>
    private static void AddSimSwitch(Dictionary<string, SimVarDefinition> v, string key, string simvar,
        string display, string off = "Off", string on = "On", string units = "bool")
        => v[key] = new SimVarDefinition
        {
            Name = simvar, DisplayName = display, Type = SimVarType.SimVar, Units = units,
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true,
            ValueDescriptions = new Dictionary<double, string> { [0] = off, [1] = on }
        };

    /// <summary>Stock SimVar-backed selector with described positions, written by the router.</summary>
    private static void AddSimState(Dictionary<string, SimVarDefinition> v, string key, string simvar,
        string display, Dictionary<double, string> descriptions, string units = "number")
        => v[key] = new SimVarDefinition
        {
            Name = simvar, DisplayName = display, Type = SimVarType.SimVar, Units = units,
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ValueDescriptions = descriptions
        };

    /// <summary>Momentary push button; MainForm routes the press to HandleUIVariableSet(key, 1).</summary>
    private static void AddButton(Dictionary<string, SimVarDefinition> v, string key, string display, string? help = null)
        => v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Never, IsAnnounced = false,
            ValueDescriptions = new Dictionary<double, string> { [0] = "Released", [1] = "Pressed" },
            RenderAsButton = true, IsMomentary = true, SuppressRestingButtonState = true, HelpText = help
        };

    /// <summary>
    /// Marks a momentary button whose press another row's spoken change already confirms (the autothrottle state
    /// after AT, the starter light after STARTER): the press then says nothing of its own while that row speaks
    /// ([C680-25], CORE-7). The row may be in another panel's dictionary; the tests check it exists and speaks.
    /// </summary>
    private static void ConfirmedBy(Dictionary<string, SimVarDefinition> v, string buttonKey, string readBackKey)
    {
        if (!v.TryGetValue(buttonKey, out var def) || !def.IsMomentary)
            throw new ArgumentException($"no momentary button {buttonKey} to mark", nameof(buttonKey));
        PressReadBackMarks[buttonKey] = readBackKey;
    }

    /// <summary>Marks a momentary button whose handler speaks its own result (the CVR's "… done").</summary>
    private static void SpeaksOwnResult(Dictionary<string, SimVarDefinition> v, string buttonKey) => ConfirmedBy(v, buttonKey, buttonKey);

    // Filled as each definition builds its variables (definitions can be built on several threads at once).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> PressReadBackMarks = new(StringComparer.Ordinal);

    /// <summary>The row whose change confirms a button's press (the button itself: its handler speaks), or null. For the tests.</summary>
    internal static string? PressReadBackOf(string buttonKey) => PressReadBackMarks.TryGetValue(buttonKey, out var row) ? row : null;

    /// <summary>
    /// "&lt;name&gt; pressed" for a press of a momentary button with no readable state ([C680-25], CORE-7), as
    /// MainForm's fallback and the 757 say it; null when the press is confirmed otherwise: the button reads its own
    /// state (<see cref="SimVarDefinition.StateVariable"/>), its handler speaks, or the row marked by
    /// <see cref="ConfirmedBy"/> will speak the change (<paramref name="readBackSpeaks"/>: not muted, the FMA read).
    /// The set is the definition's own momentary rows, never a list of names.
    /// </summary>
    internal string? PressConfirmation(string varKey, double value, Func<string, bool> readBackSpeaks)
    {
        if (value < 0.5 || !GetVariables().TryGetValue(varKey, out var def) || !def.IsMomentary || !def.RenderAsButton) return null;
        if (!string.IsNullOrEmpty(def.StateVariable)) return null;
        if (PressReadBackMarks.TryGetValue(varKey, out var row) && (row == varKey || readBackSpeaks(row))) return null;
        return $"{def.DisplayName} pressed";
    }

    /// <summary>Whether a read-back row speaks now: the FMA while it reads and is on, any other row while not muted in Ctrl+M.</summary>
    private bool ReadBackSpeaks(string row)
        => row == FmaMuteKey ? _fmaMonitor?.IsReading == true && !IsFmaMuted
                             : !Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(row);

    /// <summary>
    /// Typed value entry. The key MUST contain "_SET" (that renders the text box, applied by Enter). Its units and
    /// accepted range reach the pilot as the field's <see cref="SimVarDefinition.EntryHelpText"/>, which the reader
    /// says on focus; HelpText never reaches a typed field ([DA40S-6]).
    /// </summary>
    private static void AddTyped(Dictionary<string, SimVarDefinition> v, string key, string display, string units,
        string range, string? currentKey = null)
    {
        if (!key.Contains("_SET")) throw new ArgumentException("typed entry keys must contain _SET", nameof(key));
        v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = "Set " + display, Type = SimVarType.LVar, Units = units,
            UpdateFrequency = UpdateFrequency.Never, IsAnnounced = false,
            CurrentValueSourceKey = currentKey ?? string.Empty, EntryHelpText = TypedEntryHelp(units, range)
        };
    }

    /// <summary>What the reader says about a typed field: its units, the range it takes, and that Enter sets it.</summary>
    internal static string TypedEntryHelp(string units, string range) => $"Units: {units}. Range: {range}. Press Enter to set.";

    /// <summary>Read-only numeric row from an L:var.</summary>
    private static void AddReadout(Dictionary<string, SimVarDefinition> v, string key, string lvar, string display,
        string units, string format)
        => v[key] = new SimVarDefinition
        {
            Name = lvar, DisplayName = display, Type = SimVarType.LVar, Units = units,
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true, Format = format
        };

    /// <summary>Read-only numeric row from a stock SimVar.</summary>
    private static void AddSimReadout(Dictionary<string, SimVarDefinition> v, string key, string simvar, string display,
        string units, string format)
        => v[key] = new SimVarDefinition
        {
            Name = simvar, DisplayName = display, Type = SimVarType.SimVar, Units = units,
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true, Format = format
        };

    /// <summary>Read-only two-state row (a lamp, a valve) from an L:var or a SimVar.</summary>
    private static void AddFlag(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        string off, string on, bool simvar = false)
        => v[key] = new SimVarDefinition
        {
            Name = name, DisplayName = display, Type = simvar ? SimVarType.SimVar : SimVarType.LVar,
            Units = simvar ? "bool" : "number", UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false,
            RenderAsReadOnlyStatus = true, ValueDescriptions = new Dictionary<double, string> { [0] = off, [1] = on }
        };

    /// <summary>
    /// A cockpit light that SPEAKS when it changes ("Left ELEC Light: EMER bus connected"): an
    /// <see cref="AddFlag"/> made Continuous and announced, so it also earns its own Ctrl+M row that
    /// mutes it. The words say what the vendor's own code sets the light from, never a guessed legend.
    /// </summary>
    private static void AddLamp(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        string off, string on, bool simvar = false)
    {
        AddFlag(v, key, name, display, off, on, simvar);
        v[key].UpdateFrequency = UpdateFrequency.Continuous;
        v[key].IsAnnounced = true;
    }

    /// <summary>
    /// Pairs a switch the pilot sets with the light that shows what the system did: a pick on the
    /// panel silences the light's change for the echo window (the screen reader already said the pick,
    /// CORE-7), whatever value it lands on, since the light's encoding is not the switch's.
    /// </summary>
    private static void PairLamp(Dictionary<string, SimVarDefinition> v, string switchKey, string lampKey)
    {
        v[switchKey].UiEchoVariable = lampKey;
        v[lampKey].UiEchoMatchesAnyValue = true;
    }

    /// <summary>Read-only described state with more than two positions.</summary>
    private static void AddStateReadout(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        Dictionary<double, string> descriptions, bool simvar = false, string units = "number")
        => v[key] = new SimVarDefinition
        {
            Name = name, DisplayName = display, Type = simvar ? SimVarType.SimVar : SimVarType.LVar, Units = units,
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true,
            ValueDescriptions = descriptions
        };

    /// <summary>A row MSFSBA computes: the name is the key (no such L:var, the sim answers 0) and TryGetDisplayOverride renders it.</summary>
    private static void AddDerived(Dictionary<string, SimVarDefinition> v, string key, string display)
        => v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.OnRequest, IsAnnounced = false, RenderAsReadOnlyStatus = true
        };

    /// <summary>
    /// A background state that SPEAKS on change (the master lamps): Continuous + announced with
    /// value-only phrases, so the pilot hears "Master caution" and knows to press Alt+E.
    /// </summary>
    private static void AddAnnounced(Dictionary<string, SimVarDefinition> v, string key, string name, string display,
        string offPhrase, string onPhrase)
        => v[key] = new SimVarDefinition
        {
            Name = name, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, AnnounceValueOnly = true,
            RenderAsReadOnlyStatus = true, ValueDescriptions = new Dictionary<double, string> { [0] = offPhrase, [1] = onPhrase }
        };

    /// <summary>Promote a readout into the batch cache for a hotkey or a derived row; announced to earn the slot, silenced by name.</summary>
    private static void Cache(Dictionary<string, SimVarDefinition> v, string key)
    {
        v[key].UpdateFrequency = UpdateFrequency.Continuous;
        v[key].IsAnnounced = true;
        v[key].ExcludeFromMonitorManager = true;
        SilentCachedReadouts.TryAdd(key, 0);
    }

    // Filled as each definition builds its variables; definitions can be built on several threads at once.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> SilentCachedReadouts = new(StringComparer.Ordinal);

    /// <summary>The truthful answer to "will this speak" for the tests.</summary>
    public static IReadOnlyCollection<string> SilentCachedReadoutKeys => SilentCachedReadouts.Keys.ToArray();

    private static bool IsSilentCachedReadout(string key) => SilentCachedReadouts.ContainsKey(key);

    /// <summary>Cache read for the hotkeys and derived rows. Null until the variable has been delivered.</summary>
    private static double? ReadNow(SimConnectManager simConnect, string key) => simConnect.GetCachedVariableValue(key);

    /// <summary>
    /// Conditional stock toggle: fires the event only when the SimVar disagrees with the pick. Unique ([C680-24]):
    /// the same pick twice in a row is byte-identical, and the switch may have been moved in the cockpit between them.
    /// </summary>
    private static void ToggleTo(SimConnectManager simConnect, string simvar, string unit, bool on, string toggleEvent)
        => simConnect.ExecuteCalculatorCodeUnique($"(A:{simvar}, {unit}) {(on ? 0 : 1)} == if{{ 1 (>K:{toggleEvent}) }}");

    /// <summary>As <see cref="ToggleTo"/>, keyed on an L:var 0/1.</summary>
    private static void ToggleToLVar(SimConnectManager simConnect, string lvar, bool on, string toggleEvent)
        => simConnect.ExecuteCalculatorCodeUnique(ToggleToLVarCode(lvar, on, toggleEvent));

    internal static string ToggleToLVarCode(string lvar, bool on, string toggleEvent)
        => $"(L:{lvar}) 0 {(on ? "==" : "!=")} if{{ 1 (>K:{toggleEvent}) }}";

    /// <summary>
    /// Press-and-release of an L:var button: 1 now, 0 after <paramref name="holdMs"/> on the UI
    /// thread's timer (SimConnect writes are never made from a pool thread in this app). A press
    /// left at 1 is a button held down for the whole session. Both writes go by calculator on the
    /// unique path ([C680-24]), as the fire panel's held pushes (<see cref="C680Commands.ReleaseOf"/>):
    /// a second press of the same button repeats the same two strings.
    /// </summary>
    private static void Pulse(SimConnectManager simConnect, string lvar, int holdMs = 300)
    {
        var (press, release) = PulseCodes(lvar);
        simConnect.ExecuteCalculatorCodeUnique(press);
        var t = new System.Windows.Forms.Timer { Interval = Math.Max(50, holdMs) };
        t.Tick += (_, _) => { t.Stop(); t.Dispose(); simConnect.ExecuteCalculatorCodeUnique(release); };
        t.Start();
    }

    /// <summary>
    /// A key whose write is the plain <c>SetLVar</c> of the row's own L:var (a value pick, never valueless): the
    /// four panels' plain lists. For the tests: no momentary button may take this path ([C680-24]).
    /// </summary>
    internal static bool IsPlainLVarWrite(string key)
        => LeftTiltPlainLVars.Contains(key) || RightTiltPlainLVars.Contains(key)
           || GlareshieldPlainLVars.Contains(key) || PedestalPlainLVars.Contains(key);

    /// <summary>The press and release strings of <see cref="Pulse"/>. Pure, for the tests.</summary>
    internal static (string Press, string Release) PulseCodes(string lvar) => ($"1 (>L:{lvar})", $"0 (>L:{lvar})");

    /// <summary>Invariant fixed-point for RPN — never default interpolation (see architecture.md).</summary>
    private static string Rpn(double value) => value.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

    private static string N(double? v, string format = "0")
        => v == null ? "not read" : v.Value.ToString(format, System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>The definition's own copy of every delivered value, for derived rows and hotkeys without a SimConnectManager.</summary>
    private readonly Dictionary<string, double> _live = new(StringComparer.Ordinal);
    private double Live(string key) => _live.TryGetValue(key, out var x) ? x : 0;
    private bool Has(string key) => _live.ContainsKey(key);
}
