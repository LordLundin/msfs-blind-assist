using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.SimConnect;
using MSFSBlindAssist.Utils.Logging;
using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Skyward Simulations Cessna Citation Sovereign+ (C680, MSFS 2024). No WASM: every switch is a
/// plain L:SW_SOV_* written through the calculator path, batteries/starters/run-stop are the stock
/// B: inputs, the autopilot is the stock G3000 autopilot on K: events, the four touchscreens and
/// the EFB are Coherent HTML driven by DOM clicks and the Working Title GTC H: events.
///
/// STUDY-LEVEL, NOT SIMPLIFIED. Every control a sighted pilot can reach from either seat is
/// exposed, in the vendor checklist's own words; MSFSBA reports and never decides.
/// Assessed live 2026-09-09; see docs/citation680.md and docs/citation680-variables.md.
///
/// ⚠️ Reads during development are verified through a Coherent view (tools/coherent-eval.ps1),
/// never through the SimConnect MCP's MobiFlight list — GSX crowds the vendor's names out of it.
/// </summary>
public partial class SkywardC680Definition : BaseAircraftDefinition
{
    public override string AircraftName => "Skyward Citation Sovereign+";
    public override string AircraftCode => "SKYWARD_C680";

    // ==================================================================================
    // Panel structure — the real Sovereign+ cockpit. Sections are cockpit areas, panels the
    // switch groups a Sovereign pilot names. Panel names key a FLAT dictionary, so none repeats.
    // ==================================================================================

    // Not panels: what a touchscreen or the vendor EFB owns (radios, FMS, doors, ground equipment,
    // fuel and payload, water, the EFB's options) - the touchscreen windows and the EFB window do those.
    public override Dictionary<string, List<string>> GetPanelStructure() => new()
    {
        ["Glareshield"] = new() { AutopilotPanel, WarningPanel, StandbyPanel },
        ["Left Tilt Panel"] = new() { ElectricalPanel, ApuPanel, StartPanel, AntiIcePanel, ExteriorLightsPanel, InteriorLightingPanel },
        ["Right Tilt Panel"] = new() { PressPanel, EnvironmentPanel, HydraulicsPanel, FuelPanel, OxygenPanel },
        ["Pedestal"] = new() { ThrustPanel, FlapsPanel, GearPanel, FlightControlsPanel, YokePanel, SignsPanel },
        ["Circuit Breakers"] = C680BreakerBuses.Panels().Select(p => p.Title).ToList(),
        ["Simulation"] = new() { SeatPanel }
    };

    private const string AutopilotPanel = "Autopilot and Flight Director", WarningPanel = "Warning and Fire", StandbyPanel = "Standby Instrument",
        ElectricalPanel = "Electrical", ApuPanel = "APU", StartPanel = "Engine Start", AntiIcePanel = "Anti-Ice",
        ExteriorLightsPanel = "Exterior Lights", InteriorLightingPanel = "Interior Lighting",
        PressPanel = "Pressurization and Bleed", EnvironmentPanel = "Cabin Environment", HydraulicsPanel = "Hydraulics",
        FuelPanel = "Fuel", OxygenPanel = "Oxygen and Emergency",
        ThrustPanel = "Thrust and Autothrottle", FlapsPanel = "Flaps Speedbrakes and Trim", GearPanel = "Gear and Brakes",
        FlightControlsPanel = "Flight Controls", YokePanel = "Yoke", SignsPanel = "Passenger Signs and Cabin",
        SeatPanel = "Crew Seat";

    // ==================================================================================
    // Panel controls. EVERY panel gets an entry even while empty — MainForm's panel build
    // returns early for a panel absent from GetPanelControls() and the panel then renders
    // completely blank (the HS787 Flight Data trap).
    // ==================================================================================

    protected override Dictionary<string, List<string>> BuildPanelControls()
    {
        var controls = new Dictionary<string, List<string>>();
        foreach (var panels in GetPanelStructure().Values)
            foreach (var panel in panels) controls[panel] = new List<string>();
        controls[ElectricalPanel] = new(ElectricalControls);
        controls[ApuPanel] = new(ApuControls);
        controls[StartPanel] = new(StartControls);
        controls[AntiIcePanel] = new(AntiIceControls);
        controls[ExteriorLightsPanel] = new(ExteriorLightsControls);
        controls[InteriorLightingPanel] = new(InteriorLightingControls);
        controls[PressPanel] = new(PressControls);
        controls[EnvironmentPanel] = new(EnvironmentControls);
        controls[HydraulicsPanel] = new(HydraulicsControls);
        controls[FuelPanel] = new(FuelControls);
        controls[OxygenPanel] = new(OxygenControls);
        controls[AutopilotPanel] = new(AutopilotControls);
        controls[WarningPanel] = new(WarningControls);
        controls[StandbyPanel] = new(StandbyControls);
        controls[ThrustPanel] = new(ThrustControls);
        controls[FlapsPanel] = new(FlapsControls);
        controls[GearPanel] = new(GearControls);
        controls[FlightControlsPanel] = new(FlightControlsControls);
        controls[YokePanel] = new(YokeControls);
        controls[SignsPanel] = new(SignsControls);
        foreach (var bus in C680BreakerBuses.Panels()) controls[bus.Title] = new(bus.Keys);
        controls[SeatPanel] = new(SeatControls);
        return controls;
    }

    /// <summary>
    /// The shared base variables first, as every aircraft: the ground state, the 1,000-foot and ground-speed
    /// call-outs, the landing rate, the glideslope and pitch-trim call-outs, hand fly and visual guidance all
    /// read them ([C680-22]). A C680 row reading the same quantity points at the base key, never a second
    /// batched copy of its SimVar (VAR-7): the Gear panel's ground row is <c>SIM_ON_GROUND</c>.
    /// </summary>
    protected override Dictionary<string, SimVarDefinition> BuildVariables()
    {
        var vars = GetBaseVariables();
        void Add(Dictionary<string, SimVarDefinition> more) { foreach (var kv in more) vars[kv.Key] = kv.Value; }
        Add(BuildLeftTiltVariables());
        Add(BuildRightTiltVariables());
        Add(BuildGlareshieldVariables());
        Add(BuildPedestalVariables());
        Add(BuildAvionicsVariables());
        Add(BuildBreakerVariables());
        Add(BuildCabinVariables());
        Add(BuildSimulationVariables());
        Add(BuildCasVariables());
        Add(BuildFmaVariables());
        return vars;
    }

    public override Dictionary<string, List<string>> GetPanelDisplayVariables() => new()
    {
        [ElectricalPanel] = C680ElectricalSources.Keys(C680ElectricalSources.Electrical, Sim),
        [ApuPanel] = C680ElectricalSources.Keys(C680ElectricalSources.Apu, Sim),
        [StartPanel] = new(StartDisplay),
        [AntiIcePanel] = new(AntiIceDisplay),
        [ExteriorLightsPanel] = new(ExteriorLightsDisplay),
        [PressPanel] = new(PressDisplay),
        [EnvironmentPanel] = new(EnvironmentDisplay),
        [HydraulicsPanel] = new(HydraulicsDisplay),
        [FuelPanel] = new(FuelDisplay),
        [OxygenPanel] = new(OxygenDisplay),
        [AutopilotPanel] = new(AutopilotDisplay),
        [WarningPanel] = new(WarningDisplay),
        [StandbyPanel] = new(StandbyDisplay),
        [ThrustPanel] = new(ThrustDisplay),
        [FlapsPanel] = new(FlapsDisplay),
        [GearPanel] = new(GearDisplay),
        [FlightControlsPanel] = new(FlightControlsDisplay),
        [YokePanel] = new(YokeDisplay)
    };
    public override Dictionary<string, string> GetButtonStateMapping() => new();

    /// <summary>
    /// Both simulators' keys of a per-simulator control sit in its panel's list; the panel shows the running
    /// simulator's one (<see cref="C680ElectricalSources.Switches"/>, Unknown as 2024), as the status rows do.
    /// </summary>
    public override bool IsPanelControlVisible(string varKey, SimConnectManager? simConnect)
        => C680ElectricalSources.IsShownIn(varKey, Sim);

    /// <summary>The variables Ctrl+M lists: the other simulator's per-simulator controls left out.</summary>
    public Dictionary<string, SimVarDefinition> MonitorVariables()
        => GetVariables().Where(kv => C680ElectricalSources.IsShownIn(kv.Key, Sim)).ToDictionary(kv => kv.Key, kv => kv.Value);

    // The G3000 autopilot takes values: preselect, bug, V/S and speed are all stock SET events.
    public override FCUControlType GetAltitudeControlType() => FCUControlType.SetValue;
    public override FCUControlType GetHeadingControlType() => FCUControlType.SetValue;
    public override FCUControlType GetSpeedControlType() => FCUControlType.SetValue;
    public override FCUControlType GetVerticalSpeedControlType() => FCUControlType.SetValue;

    /// <summary>Super-mid bizjet: Vref 110 from the vendor's landing V-speed group, Vapp 117.</summary>
    public override VisualGuidanceProfile GetVisualGuidanceProfile() => new()
    {
        TypicalApproachAoaDeg = 4.0, ReferenceVrefKnots = 110.0, MaxPitchRateDegPerSec = 2.5, MaxBankRateDegPerSec = 4.0,
        GlideslopeAltitudeBiasFt = 40.0, FlareAltitudeBiasFt = 20.0, FlareTriggerWheelHeightFt = 30.0,
        TonePitchRangeDeg = 10.0
    };

    /// <summary>Pilot / Copilot, from the saved setting.</summary>
    public C680Seat.Side CurrentSeat => C680Seat.FromSetting(Settings.SettingsManager.Current.C680CrewSeat);

    // ==================================================================================
    // Writes — each panel owns its keys; the router tries them in turn.
    // ==================================================================================

    public override bool HandleUIVariableSet(string varKey, double value, SimVarDefinition varDef,
        SimConnectManager simConnect, ScreenReaderAnnouncer announcer)
    {
        // A mode set from the panel's combo or the Ctrl+P button: the screen reader has read the pick or the
        // button's new name, so the FMA leaves out the part that only repeats that mode (CORE-7).
        if (FmaModeRows.Contains(varKey)) NoteFmaPress(FmaEchoLabel(varDef));
        if (varKey == "C680_GEAR" && C680Commands.GearRefusal(value, ReadNow(simConnect, "C680_GEAR_SOLENOID")) is { } refusal)
        {
            // The aircraft keeps the handle down; send the pilot's input anyway (it is the model's to refuse) and say why.
            RunCommands(varKey, value, simConnect);
            announcer.AnnounceImmediate(refusal);
            simConnect.RequestVariable("C680_GEAR", forceUpdate: true);
            return true;
        }
        if (varKey == "C680_STBY_PWR" && value > 1.5) { HoldStandbyTest(simConnect); return true; }
        if (varKey == "C680_STBY_PWR" && Sim == C680Sim.Fs2020) { SetStandbyFs2020(value > 0.5 ? 1 : 0, simConnect); return true; }
        if (varKey == "C680_PARK_BRAKE") { SetParkingBrake(value > 0.5, simConnect, announcer); return true; }
        if (varKey == "C680_TRIM_PITCH_SET")
        {
            RunCommands(varKey, value, simConnect);
            announcer.Announce(NoteTypedPitchTrim(value));
            return true;
        }
        if (RunCommands(varKey, value, simConnect))
        {
            if (C680Commands.SpringsFromResetToOff(varKey) && value > 1.5) After(1000, () => RunCommands(varKey, 1, simConnect));
            // A 2020 GEN control shows the line, which the aircraft may keep as it was (the APU generator stays off
            // line while the left one is on): read it again once the plugin has acted, so the combo shows the line, not the pick.
            if (C680ElectricalSources.ShowsLineNotSwitch(varKey)) After(2000, () => simConnect.RequestVariable(varKey, forceUpdate: true));
            if (C680Commands.ReleaseOf(varKey) is { } release) After(500, () => simConnect.ExecuteCalculatorCodeUnique(release));
            return true;
        }
        if (HandleLeftTiltSet(varKey, value, simConnect)) return true;
        if (HandleRightTiltSet(varKey, value, simConnect, announcer)) return true;
        if (HandleGlareshieldSet(varKey, value, simConnect)) return true;
        if (HandlePedestalSet(varKey, value, simConnect, announcer)) return true;
        if (HandleAvionicsSet(varKey, value, simConnect)) return true;
        if (HandleBreakerSet(varKey, value, simConnect)) return true;
        if (HandleSimulationSet(varKey, value, simConnect)) return true;
        return base.HandleUIVariableSet(varKey, value, varDef, simConnect, announcer);
    }

    /// <summary>Runs <see cref="C680Commands"/>' writes for a key it owns, in the running simulator's form; false hands the key to the older handlers.</summary>
    private bool RunCommands(string varKey, double value, SimConnectManager sc)
    {
        var commands = C680Commands.For(varKey, value, Sim);
        if (commands.Count == 0) return false;
        foreach (var c in commands)
        {
            if (c.Unique) sc.ExecuteCalculatorCodeUnique(c.Code);
            else sc.ExecuteCalculatorCode(c.Code);
        }
        return true;
    }

    /// <summary>
    /// STBY PWR TEST is spring-loaded: the aircraft reads it only while it is held, so the write
    /// repeats every 50 ms for three seconds (the green LED stays lit through a good test) and the
    /// switch is then released to OFF, where the spring leaves it.
    /// </summary>
    private void HoldStandbyTest(SimConnectManager sc)
    {
        int generation = ++_standbyGeneration;
        var test = C680Commands.For("C680_STBY_PWR", 2, Sim)[0].Code;
        var started = DateTime.UtcNow;
        var t = new System.Windows.Forms.Timer { Interval = 50 };
        t.Tick += (_, _) =>
        {
            // A newer STBY PWR pick ends the hold without the release: that pick sets the switch.
            if (generation != _standbyGeneration) { t.Stop(); t.Dispose(); return; }
            if ((DateTime.UtcNow - started).TotalMilliseconds < 3000) { sc.ExecuteCalculatorCodeUnique(test); return; }
            t.Stop(); t.Dispose();
            if (Sim == C680Sim.Fs2020) SetStandbyFs2020(1, sc);
            else RunCommands("C680_STBY_PWR", 1, sc);
        };
        sc.ExecuteCalculatorCodeUnique(test);
        t.Start();
    }

    // Each STBY PWR pick or Test hold takes a new number; an older closed loop or hold stops at its next step.
    private int _standbyGeneration;

    /// <summary>
    /// MSFS 2020 STBY PWR On (0) or Off (1), closed-loop (<see cref="C680StandbyPower"/>): the STBY template
    /// can write its own position back and undo a write (after a held TEST, measured), so each write is read
    /// back after it settles and sent again until the switch and battery 3 agree, a few times at most. If it
    /// never takes, that is logged once and the switch is read again, so the combo shows the real position.
    /// Runs on the UI thread: each await resumes there, as every SimConnect write in this app must.
    /// </summary>
    private async void SetStandbyFs2020(int position, SimConnectManager sc)
    {
        int generation = ++_standbyGeneration;
        try
        {
            for (int sends = 1; ; sends++)
            {
                RunCommands("C680_STBY_PWR", position, sc);
                await Task.Delay(C680StandbyPower.SettleMs);
                if (generation != _standbyGeneration) return;
                double? sw = await sc.ReadFreshAsync("C680_STBY_PWR", 1000);
                double? batt = await sc.ReadFreshAsync("C680_STBY_BATT_FS2020", 1000);
                if (generation != _standbyGeneration) return;
                switch (C680StandbyPower.After(position, sw, batt, sends))
                {
                    case C680StandbyStep.Done:
                        if (sends > 1) Log.Info("C680", $"STBY PWR {(position == 0 ? "On" : "Off")} took on write {sends}");
                        return;
                    case C680StandbyStep.GiveUp:
                        Log.Warn("C680", $"STBY PWR {(position == 0 ? "On" : "Off")} did not take after {sends} writes: switch {sw?.ToString() ?? "unread"}, battery 3 {batt?.ToString() ?? "unread"}");
                        sc.RequestVariable("C680_STBY_PWR", forceUpdate: true);
                        return;
                }
            }
        }
        catch (Exception ex) { Log.Warn("C680", $"STBY PWR closed loop stopped: {ex.Message}"); }
    }

    // Each PARK BRAKE pick takes a new number; an older Set's hold stops at its next step. True while a Set holds the pedals.
    private int _parkBrakeGeneration;
    private bool _parkBrakePedalsHeld;

    /// <summary>
    /// PARK BRAKE ([C680-23], <see cref="C680ParkingBrake"/>). Release is the plain handle write. Set sends full
    /// braking with the handle, holds it, lets the pedals go, then reads back whether the brakes hold and says
    /// so once: "Parking brake held", or why not. A newer pick takes over: a newer Set holds the pedals itself, a
    /// Release lets them go at once, and the older Set says nothing. Runs on the UI thread: each await resumes
    /// there, as every SimConnect write in this app must (SIM-20).
    /// </summary>
    private async void SetParkingBrake(bool set, SimConnectManager sc, ScreenReaderAnnouncer announcer)
    {
        int generation = ++_parkBrakeGeneration;
        RunCommands("C680_PARK_BRAKE", set ? 1 : 0, sc);
        if (!set)
        {
            if (_parkBrakePedalsHeld) { _parkBrakePedalsHeld = false; sc.ExecuteCalculatorCodeUnique(C680Commands.ParkBrakePedalsRelease.Code); }
            return;
        }
        _parkBrakePedalsHeld = true;
        try
        {
            await Task.Delay(C680ParkingBrake.HoldMs);
            if (generation != _parkBrakeGeneration) return;   // the newer pick owns the pedals
            _parkBrakePedalsHeld = false;
            sc.ExecuteCalculatorCodeUnique(C680Commands.ParkBrakePedalsRelease.Code);
            double? held = await sc.ReadFreshAsync("C680_PARK_BRAKE_STATE", 1500);
            double? psi = ReadNow(sc, "C680_HYD_PSI");   // batched every cycle: a cycle old at most
            if (generation != _parkBrakeGeneration) return;
            var outcome = C680ParkingBrake.Decide(held, psi);
            if (outcome != C680ParkBrakeOutcome.Held)
                Log.Info("C680", $"PARK BRAKE Set: {outcome}, brakes {held?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unread"}, " +
                    $"hydraulic pressure {psi?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "unread"} psi");
            if (C680ParkingBrake.Message(outcome, psi) is { } message) announcer.Announce(message);
        }
        catch (Exception ex)
        {
            Log.Warn("C680", $"PARK BRAKE Set stopped: {ex.Message}");
            if (_parkBrakePedalsHeld && generation == _parkBrakeGeneration)
            {
                _parkBrakePedalsHeld = false;
                try { sc.ExecuteCalculatorCodeUnique(C680Commands.ParkBrakePedalsRelease.Code); } catch { }
            }
        }
    }

    /// <summary>One-shot on the UI thread's timer (SimConnect writes never come from a pool thread in this app).</summary>
    private static void After(int ms, Action action)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += (_, _) => { t.Stop(); t.Dispose(); action(); };
        t.Start();
    }

    // ==================================================================================
    // Readouts — the FCU-style dialogs speak the cached targets; derived rows render here.
    // ==================================================================================

    public override void RequestFCUAltitude(SimConnectManager sc, ScreenReaderAnnouncer a)
        => a.AnnounceImmediate(Compose("Altitude preselect", ReadNow(sc, "C680_AP_ALT_SEL"), "feet"));
    public override void RequestFCUHeading(SimConnectManager sc, ScreenReaderAnnouncer a)
        => a.AnnounceImmediate(Compose("Heading bug", ReadNow(sc, "C680_AP_HDG_BUG"), "degrees"));
    public override void RequestFCUSpeed(SimConnectManager sc, ScreenReaderAnnouncer a)
        => a.AnnounceImmediate((ReadNow(sc, "C680_AP_SPD_IS_MACH") ?? 0) > 0.5
            ? $"Mach target {N(ReadNow(sc, "C680_AP_MACH_TGT"), "0.00")}"
            : Compose("Speed target", ReadNow(sc, "C680_AP_SPD_TGT"), "knots"));
    public override void RequestFCUVerticalSpeed(SimConnectManager sc, ScreenReaderAnnouncer a)
        => a.AnnounceImmediate(Compose("Vertical speed target", ReadNow(sc, "C680_AP_VS_TGT"), "feet per minute"));
    private static string Compose(string what, double? value, string units) => value == null ? $"{what} not yet read" : $"{what} {value:0} {units}";

    public override bool TryGetDisplayOverride(string varKey, double value, out string displayText)
    {
        switch (varKey)
        {
            // The FADEC publishes N1 targets as fractions of 100 percent.
            case "C680_FADEC_TGT_L": case "C680_FADEC_TGT_R": case "C680_FADEC_MAX_L": case "C680_FADEC_MAX_R":
                displayText = (value * 100).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " percent";
                return true;
        }
        if (TryAvionicsDisplay(varKey, value, out displayText)) return true;
        if (TrySimulationDisplay(varKey, out displayText)) return true;
        if (TryFmaDisplay(varKey, out displayText)) return true;
        return base.TryGetDisplayOverride(varKey, value, out displayText);
    }

    /// <summary>
    /// The Ctrl+P autopilot window; reused while open. Its presses write past the panel path that marks a pick in
    /// MainForm's echo window, so it marks them itself through <c>SuppressUiEcho</c>, the PMDG and MD-11 Ctrl+P
    /// windows' arrangement.
    /// </summary>
    public void ShowAutopilotWindow(SimConnectManager sc, ScreenReaderAnnouncer a, Form? parentForm = null)
        => ShowWindow("autopilot", () => new Forms.Citation680.C680AutopilotWindow(this, sc, a,
            (key, expected) => (parentForm as MainForm)?.SuppressUiEcho(key, expected)));

    // ==================================================================================
    // Updates — returning true means handled; the generic announcer never runs for that key.
    // ==================================================================================

    public override bool ProcessSimVarUpdate(string varName, double value, ScreenReaderAnnouncer announcer)
    {
        _live[varName] = value;
        if (!C680ElectricalSources.IsShownIn(varName, Sim)) return true;   // the other simulator's control: a wrong reading here ([C680-18])
        if (IsCasPseudoVariable(varName)) return true;   // the Ctrl+M rows carry mutes only; the CAS monitor speaks
        if (IsFmaPseudoVariable(varName)) return true;   // likewise the FMA monitor
        if (IsSilentCachedReadout(varName)) return true;
        if (FmaSpeaksFor(varName)) return true;          // a mode row: the FMA line says it, once (CORE-7)
        return base.ProcessSimVarUpdate(varName, value, announcer);
    }

    // ==================================================================================
    // Hotkeys — the readouts and display windows live in .Hotkeys.cs.
    // ==================================================================================

    public override bool HandleHotkeyAction(HotkeyAction action, SimConnectManager simConnect,
        ScreenReaderAnnouncer announcer, Form parentForm, HotkeyManager hotkeyManager)
    {
        if (HandleC680Hotkey(action, simConnect, announcer, parentForm, hotkeyManager)) return true;
        if (HandleCasHotkey(action, announcer, hotkeyManager)) return true;
        if (HandleSynopticHotkey(action, announcer, hotkeyManager)) return true;
        if (action == HotkeyAction.MonitorManager)
        {
            (parentForm as MainForm)?.ShowC680MonitorManagerDialog();
            return true;
        }
        return base.HandleHotkeyAction(action, simConnect, announcer, parentForm, hotkeyManager);
    }

    private readonly Dictionary<string, Form> _windows = new(StringComparer.Ordinal);

    /// <summary>Reuse an open window by id, else create, track and show it.</summary>
    private void ShowWindow(string id, Func<Form> factory)
    {
        if (_windows.TryGetValue(id, out var existing) && !existing.IsDisposed) { BringForward(existing); return; }
        var w = factory();
        _windows[id] = w;
        w.FormClosed += (_, _) => _windows.Remove(id);
        BringForward(w);
    }

    /// <summary>
    /// A hotkey fires while the sim has the foreground, so a plain Show() opens the window behind
    /// it, where the screen reader never sees it. Same sequence as BBS757DisplayForm.ShowForm and
    /// ValueInputForm's Load: the TopMost toggle is what lifts it over the sim.
    /// </summary>
    private static void BringForward(Form w)
    {
        if (w.WindowState == FormWindowState.Minimized) w.WindowState = FormWindowState.Normal;
        w.Show();
        w.BringToFront();
        w.Activate();
        w.TopMost = true;
        w.TopMost = false;
    }

    // The vendor EFB (Shift+T) in the shared tablet window, over the one inspector socket its view
    // takes (C680-4). The window hides on close and the socket stays open, idle, until the aircraft
    // is switched; the page is read only while the window shows.
    private CoherentPmdgEfbClient? _efbClient;
    private Forms.FBWA380.FbwEfbForm? _efbForm;

    private void ShowEfb(ScreenReaderAnnouncer ann)
    {
        if (_efbClient == null) { _efbClient = CoherentPmdgEfbClient.ForC680(); _efbClient.Start(); }
        if (_efbForm == null || _efbForm.IsDisposed)
        {
            var client = _efbClient;
            var f = new Forms.FBWA380.FbwEfbForm(client, ann, "Citation Sovereign+ EFB", "EFB", "EFB");
            f.VisibleChanged += (_, _) => client.SetActive(!f.IsDisposed && f.Visible);
            _efbForm = f;
        }
        _efbClient.SetActive(true);   // covers a re-show of a window already visible
        _efbForm.ShowForm();
    }

    /// <summary>Releases every window this definition opened; MainForm calls it on an aircraft switch.</summary>
    public void DisposeWindows()
    {
        StopCasMonitor();
        try { _efbForm?.Dispose(); } catch { }
        _efbForm = null;
        try { _efbClient?.Dispose(); } catch { }
        _efbClient = null;
        foreach (var w in _windows.Values)
        {
            try { if (!w.IsDisposed) w.Close(); } catch { }
            try { w.Dispose(); } catch { }
        }
        _windows.Clear();
    }
}
