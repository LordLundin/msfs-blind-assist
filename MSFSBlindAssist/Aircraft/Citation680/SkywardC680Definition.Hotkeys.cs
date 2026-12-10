using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.Hotkeys;
using MSFSBlindAssist.Services;
using MSFSBlindAssist.SimConnect;
using System.Windows.Forms;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The Sovereign's hotkeys on the house layout. Input mode: Alt+M (or Shift+M) the MFD touchscreen
/// and Alt+P (or Ctrl+Shift+R) the PFD touchscreen, both on the Crew Seat; Alt+Shift+M (or
/// Ctrl+Shift+M) and Alt+Shift+P (or Alt+Shift+R) the other seat's; Shift+T the vendor EFB; Ctrl+P the autopilot window; Ctrl+A/H/S/V/B the
/// target dialogs. Output mode: Ctrl+Shift+C opens the MFD touchscreen on its Checklist page, Alt+P the PFD readout;
/// the readouts speak from the definition's cached rows (a row not yet delivered says so).
/// </summary>
public partial class SkywardC680Definition
{
    private bool HandleC680Hotkey(HotkeyAction action, SimConnectManager sc, ScreenReaderAnnouncer ann, Form parent, HotkeyManager hk)
    {
        switch (action)
        {
            // ---- windows
            case HotkeyAction.ShowFenixMCDU:
            case HotkeyAction.ShowC680MfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: true, CurrentSeat, ann); return true;
            case HotkeyAction.ShowRMP:
            case HotkeyAction.ShowC680PfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: false, CurrentSeat, ann); return true;
            case HotkeyAction.ShowC680OtherMfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: true, C680Seat.Other(CurrentSeat), ann); return true;
            case HotkeyAction.ShowC680OtherPfdTouchscreen: hk.ExitInputHotkeyMode(); ShowGtc(isMfd: false, C680Seat.Other(CurrentSeat), ann); return true;
            case HotkeyAction.ShowChecklistECL: hk.ExitOutputHotkeyMode(); ShowGtc(isMfd: true, CurrentSeat, ann, openPage: "Checklist"); return true;
            case HotkeyAction.FCUSetAutopilot: hk.ExitInputHotkeyMode(); ShowAutopilotWindow(sc, ann, parent); return true;
            case HotkeyAction.ShowPMDGEFB: hk.ExitInputHotkeyMode(); ShowEfb(ann); return true;   // Shift+T: the vendor EFB
            // Output Alt+P: the PFD readout (FMA, AP / YD / FD, needles), the key the Fenix, 737, 757 and DA40 open theirs on.
            case HotkeyAction.ReadDisplayPFD: hk.ExitOutputHotkeyMode(); ShowPfdReadout(sc); return true;

            // ---- output: autopilot targets
            case HotkeyAction.ReadAltitude: RequestFCUAltitude(sc, ann); return true;
            case HotkeyAction.ReadHeading: RequestFCUHeading(sc, ann); return true;
            case HotkeyAction.ReadSpeed: RequestFCUSpeed(sc, ann); return true;
            case HotkeyAction.ReadFCUVerticalSpeedFPA: RequestFCUVerticalSpeed(sc, ann); return true;

            // ---- output: speeds
            case HotkeyAction.ReadSpeedGD:
                ann.AnnounceImmediate(C680Speeds.ComposeTakeoff(ReadNow(sc, "C680_GROSS_WEIGHT"),
                    ReadNow(sc, "C680_TOLD_V1"), ReadNow(sc, "C680_TOLD_VR"), ReadNow(sc, "C680_TOLD_V2")));
                return true;
            case HotkeyAction.ReadSpeedS: ann.AnnounceImmediate(C680Speeds.ComposeLimits()); return true;
            case HotkeyAction.ReadSpeedF: ann.AnnounceImmediate(C680Speeds.ComposeFlapLimits()); return true;
            case HotkeyAction.ReadSpeedVLS:
                ann.AnnounceImmediate(C680Speeds.ComposeLanding(ReadNow(sc, "C680_GROSS_WEIGHT"),
                    ReadNow(sc, "C680_TOLD_VREF"), ReadNow(sc, "C680_TOLD_VAPP")));
                return true;
            case HotkeyAction.ReadSpeedVS: ann.AnnounceImmediate(C680Speeds.ComposeStall(ReadNow(sc, "C680_GROSS_WEIGHT"))); return true;
            case HotkeyAction.ReadSpeedVFE: ann.AnnounceImmediate(C680Speeds.ComposeVfto()); return true;

            // ---- output: engines
            // P: the engine gauges and the levers; fuel flow is on F and Shift+F with the fuel. E is not used (user, 2026-12-09).
            case HotkeyAction.ReadEngineRpm:
                _ = SpeakEnginesAsync(sc, ann);
                return true;
            case HotkeyAction.ReadEngineTemps:
                ann.AnnounceImmediate($"ITT {N(ReadNow(sc, "C680_ITT_L"))} and {N(ReadNow(sc, "C680_ITT_R"))} degrees, oil pressure {N(ReadNow(sc, "C680_OIL_P_L"))} and {N(ReadNow(sc, "C680_OIL_P_R"))} psi, oil temperature {N(ReadNow(sc, "C680_OIL_T_L"))} and {N(ReadNow(sc, "C680_OIL_T_R"))} degrees");
                return true;

            // ---- output: aircraft
            case HotkeyAction.ReadAltimeter:
            {
                double? mb = ReadNow(sc, C680Seat.PfdIndex(CurrentSeat) == 1 ? "C680_BARO_1" : "C680_BARO_2");
                if (mb == null) ann.AnnounceImmediate("Altimeter not yet read");
                else if (Math.Abs(mb.Value - 1013.25) < 0.6) ann.AnnounceImmediate("Altimeter standard, 1013");
                else ann.AnnounceImmediate(FormattableString.Invariant($"Altimeter {mb.Value:0} hectopascals, {mb.Value / AltimeterPhrase.HpaPerInHg:0.00} inches"));
                return true;
            }
            case HotkeyAction.ReadFlaps:
            {
                double? idx = ReadNow(sc, "C680_FLAPS"); double? deg = ReadNow(sc, "C680_FLAP_DEG");
                string pos = idx == null ? "not yet read" : (int)Math.Round(idx.Value) switch { 0 => "up", 1 => "1", 2 => "2", _ => "full" };
                ann.AnnounceImmediate($"Flaps {pos}, {N(deg)} degrees");
                return true;
            }
            case HotkeyAction.ReadGear:
            {
                double? handle = ReadNow(sc, "C680_GEAR");
                string GearPos(string key) { var v = ReadNow(sc, key); return v == null ? "unknown" : v.Value >= 99 ? "down" : v.Value <= 1 ? "up" : $"{v.Value:0} percent"; }
                ann.AnnounceImmediate($"Gear handle {(handle == null ? "not yet read" : handle > 0.5 ? "down" : "up")}; nose {GearPos("C680_GEAR_C")}, left {GearPos("C680_GEAR_L")}, right {GearPos("C680_GEAR_R")}");
                return true;
            }
            case HotkeyAction.ReadFuelQuantity:
                ann.AnnounceImmediate($"Fuel left {N(ReadNow(sc, "C680_FUEL_L_LB"))}, right {N(ReadNow(sc, "C680_FUEL_R_LB"))}, total {N(ReadNow(sc, "C680_FUEL_TOTAL_LB"))} pounds; fuel flow {N(Floor(ReadNow(sc, "C680_FF_L")))} and {N(Floor(ReadNow(sc, "C680_FF_R")))} pounds per hour");
                return true;
            case HotkeyAction.ReadFuelInfo:
                ann.AnnounceImmediate($"Fuel left {Kg(ReadNow(sc, "C680_FUEL_L_LB"))}, right {Kg(ReadNow(sc, "C680_FUEL_R_LB"))}, total {Kg(ReadNow(sc, "C680_FUEL_TOTAL_LB"))} kilograms; fuel flow {N(Floor(KgValue(ReadNow(sc, "C680_FF_L"))))} and {N(Floor(KgValue(ReadNow(sc, "C680_FF_R"))))} kilograms per hour");
                return true;
            // W pounds, Shift+W kilograms, as on every other aircraft.
            case HotkeyAction.ReadWaypointInfo:
            {
                double? gross = ReadNow(sc, "C680_GROSS_WEIGHT");
                ann.AnnounceImmediate(gross == null ? "Gross weight not yet read" : $"Gross weight {N(gross)} pounds");
                return true;
            }
            case HotkeyAction.ReadGrossWeightKg:
            {
                double? gross = ReadNow(sc, "C680_GROSS_WEIGHT");
                ann.AnnounceImmediate(gross == null ? "Gross weight not yet read" : $"Gross weight {Kg(gross)} kilograms");
                return true;
            }
            case HotkeyAction.ReadSquawkCode:
            {
                double? code = ReadNow(sc, "C680_XPDR_CODE"); double? state = ReadNow(sc, "C680_XPDR_STATE");
                string mode = state == null ? "" : (int)Math.Round(state.Value) switch { 0 => "off", 1 => "standby", 2 => "test", 3 => "on", 4 => "alt", 5 => "ground", _ => "" };
                ann.AnnounceImmediate(code == null ? "Squawk not yet read" : $"Squawk {((int)Math.Round(code.Value)).ToString("X4")}{(mode.Length > 0 ? ", " + mode : "")}");
                return true;
            }
            case HotkeyAction.ReadDistanceToDest:
            {
                // The G3000 publishes no destination distance (GPS FLIGHT PLAN TOTAL DISTANCE reads 0,
                // measured in flight 2026-09-15): it is summed from the FMS's own legs on the MFD view, which also says
                // whether there is a plan. Never gated on the stock GPS IS ACTIVE FLIGHT PLAN: it read 0 with a plan
                // loaded over ACARS and flown on LNAV (live 2026-12-10).
                _ = SpeakDestinationAsync(sc, ann);
                return true;
            }
            case HotkeyAction.ReadNDWaypoint:   // Ctrl+W: the next waypoint
                _ = SpeakNextWaypointAsync(sc, ann);
                return true;
            case HotkeyAction.ReadDistanceToTOD:   // the WT VNAV's own distance, with the time as the VNAV page shows it
                _ = SpeakTopOfDescentAsync(sc, ann);
                return true;

            // ---- input: targets and toggles
            // Each window speaks the value it set, so that value's settle stays quiet ([C680-45], CORE-7), and carries
            // the GMC mode buttons that go with its target, each with an Alt letter (C680ModeButtons).
            case HotkeyAction.FCUSetAltitude:
                ShowTargetWindow(action, "Set Altitude Preselect", AltitudeWhat, "100 to 47000 feet",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && v >= 100 && v <= 47000 ? (true, "") : (false, "Enter 100 to 47000"),
                    v => ApplyAltitudeTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetHeading:
                ShowTargetWindow(action, "Set Heading Bug", HeadingWhat, "0 to 359 degrees",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && v >= 0 && v <= 360 ? (true, "") : (false, "Enter 0 to 359"),
                    v => ApplyHeadingTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetSpeed:
                ShowTargetWindow(action, "Set Speed Target", SpeedWhat, "100 to 305 knots, or 0.30 to 0.80 Mach",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && ((v >= 0.3 && v <= 0.8) || (v >= 100 && v <= 305)) ? (true, "") : (false, "Enter 100 to 305 knots or 0.30 to 0.80 Mach"),
                    v => ApplySpeedTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetVS:
                ShowTargetWindow(action, "Set Vertical Speed Target", VerticalSpeedWhat, "-6000 to 6000 feet per minute",
                    s => Utils.NumberParsing.TryParseTyped(s, out var v) && v >= -6000 && v <= 6000 ? (true, "") : (false, "Enter -6000 to 6000"),
                    v => ApplyVerticalSpeedTarget(v, sc), sc, ann, parent, hk);
                return true;
            case HotkeyAction.FCUSetBaro: ShowAltimeterWindow(sc, ann, parent, hk); return true;
        }
        // The plain toggle hotkeys (Shift+A, Shift+P, Ctrl+L, Ctrl+J), built in C680Commands as every C680 write ([C680-1]).
        var toggle = C680Commands.ForHotkey(action);
        if (toggle.Count == 0) return false;
        Send(toggle, sc);
        return true;
    }

    // Ctrl+B's accepted altimeter range: the validator and the message it speaks both read these,
    // so the range the pilot hears is the range the dialog takes. They are the simulator's own measured
    // altimeter clamp (C680Commands.AltimeterMinHpa: 948 to 1084 hPa, 28.00 to 32.01 inHg; the G3000 has none).
    private const double BaroMinHpa = C680Commands.AltimeterMinHpa, BaroMaxHpa = C680Commands.AltimeterMaxHpa,
        BaroMinInHg = C680Commands.AltimeterMinInHg, BaroMaxInHg = C680Commands.AltimeterMaxInHg;
    internal static readonly string BaroRangeMessage = FormattableString.Invariant(
        $"Enter {BaroMinHpa:0} to {BaroMaxHpa:0} hPa, {BaroMinInHg:0.00} to {BaroMaxInHg:0.00} inches, or std");

    // ---- The speed and vertical speed targets: Ctrl+S / Ctrl+V and the Autopilot panel's typed fields set them
    // through the same code and confirm them in the same words, once, also when the value is the one already set (CORE-7).

    internal const string SpeedWhat = "Speed", VerticalSpeedWhat = "Vertical speed";
    private static readonly string[] SpeedTargetRows = { "C680_AP_SPD_TGT", "C680_AP_MACH_TGT", "C680_AP_SPD_IS_MACH" };

    /// <summary>"Speed set to 230 knots": the one confirmation of a typed target. Pure.</summary>
    internal static string TargetSetLine(string what, string words) => $"{what} set to {words}";

    /// <summary>"230 knots" or "Mach 0.78", as the set rounds it. Invariant culture. Pure.</summary>
    internal static string SpeedTargetWords(double v)
        => v < 1 ? FormattableString.Invariant($"Mach {v:0.00}") : FormattableString.Invariant($"{v:0} knots");

    /// <summary>"-1500 feet per minute", rounded to 100 as the set is (never "-0"). Invariant culture. Pure.</summary>
    internal static string VerticalSpeedWords(double v)
    {
        double rounded = Math.Round(v / 100) * 100 + 0.0;   // + 0.0 turns a -0 into 0
        return FormattableString.Invariant($"{rounded:0} feet per minute");
    }

    /// <summary>
    /// Sets the speed target and marks its rows said, so their settle does not say it again: now and when the set goes
    /// out after the Manual flag (<see cref="C680Commands.SpeedSetAfterManualMs"/>, [C680-5]). Returns the words.
    /// </summary>
    private string ApplySpeedTarget(double v, SimConnectManager sc)
    {
        // From FMS the set also switches the source to Manual ([C680-5]): the one line says so, and the Speed Source
        // row's own change stays quiet (CORE-7).
        bool fromFms = Has(SpeedSourceKey) && Live(SpeedSourceKey) < 0.5;
        RunCommands("C680_AP_SPD_SET", v, sc);
        string[] said = fromFms ? SpeedTargetRows.Append(SpeedSourceKey).ToArray() : SpeedTargetRows;
        MarkSpokenByUs(said);
        After(C680Commands.SpeedSetAfterManualMs, () => MarkSpokenByUs(said));
        return SpeedTargetWords(v, fromFms);
    }

    private const string SpeedSourceKey = "C680_AP_SPD_MANUAL";

    /// <summary>"230 knots", plus ", speed source Manual" when the set switched the source from FMS. Pure.</summary>
    internal static string SpeedTargetWords(double v, bool switchedToManual)
        => switchedToManual ? SpeedTargetWords(v) + ", speed source Manual" : SpeedTargetWords(v);

    /// <summary>Sets the vertical speed target and marks its row said. Returns the words.</summary>
    private string ApplyVerticalSpeedTarget(double v, SimConnectManager sc)
    {
        RunCommands("C680_AP_VS_SET", v, sc);
        MarkSpokenByUs("C680_AP_VS_TGT");
        return VerticalSpeedWords(v);
    }

    /// <summary>Output P: N1 and N2 from the cached engine rows, the levers (on-request rows) read now.</summary>
    private async Task SpeakEnginesAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        var levers = new[] { "C680_THR_L", "C680_THR_R" }.Select(k => sc.ReadFreshAsync(k, PfdReadTimeoutMs)).ToArray();
        await Task.WhenAll(levers);
        ann.AnnounceImmediate($"N1 {N(ReadNow(sc, "C680_N1_L"), "0.0")} and {N(ReadNow(sc, "C680_N1_R"), "0.0")} percent, N2 {N(ReadNow(sc, "C680_N2_L"), "0.0")} and {N(ReadNow(sc, "C680_N2_R"), "0.0")} percent, levers {N(levers[0].Result)} and {N(levers[1].Result)} percent");
    }

    /// <summary>Output D: the MFD agent's FMS distance, spoken on the UI thread the hotkey came from.</summary>
    private async Task SpeakDestinationAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        string json = await ReadFmsReplyAsync();
        ann.AnnounceImmediate(C680Destination.Compose(json, ReadNow(sc, "C680_FMS_DEST_ETE")));
    }

    /// <summary>
    /// Output Ctrl+W: the next waypoint's name, distance, bearing and time, as the DA40 says it
    /// (GpsWaypointSequencer.ComposeReadout). Distance, bearing and time come from the standing GPS
    /// frame every aircraft has; the name from the FMS's active leg on the MFD view, because the
    /// stock GPS idents go blank on procedures (see G1000Waypoints), with those idents as fallback.
    /// </summary>
    private async Task SpeakNextWaypointAsync(SimConnectManager sc, ScreenReaderAnnouncer ann)
    {
        string leg = C680Destination.ActiveLegName(await ReadFmsReplyAsync());
        var last = sc.LastGpsWaypoint;
        ann.AnnounceImmediate(last == null
            ? "Waypoint information not available yet."
            : GpsWaypointSequencer.ComposeReadout(GpsWaypointSequencer.Read(last.Value, null, leg)));
    }

    private async Task<string> ReadFmsReplyAsync()
    {
        try { return await MfdClient.InvokeAsync("__MSFSBA_C680_EIS && __MSFSBA_C680_EIS.dest ? __MSFSBA_C680_EIS.dest() : ''"); }
        catch (Exception) { return ""; }
    }

    // Fuel flow rounds down: a stopped engine reports a leftover 0.5 pounds per hour (2026-12-09), which rounded to "1".
    private static double? Floor(double? v) => v == null ? null : Math.Floor(v.Value);
    private static double? KgValue(double? lb) => lb / 2.20462;

    private static string Kg(double? lb) => lb == null ? "not read" : (lb.Value / 2.20462).ToString("0", System.Globalization.CultureInfo.InvariantCulture);

    private static string Hm(double? seconds)
    {
        if (seconds == null || seconds <= 0) return "time not available";
        var t = TimeSpan.FromSeconds(seconds.Value);
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours} hours {t.Minutes} minutes" : $"{t.Minutes} minutes";
    }

    // ---- Ctrl+B: all three altimeters (both PFDs and the standby) from one entry, or standard from its button.

    internal const string AltimetersWhat = "Altimeters", StandardWords = "standard", StandardButtonText = "&Standard";
    internal static readonly string AltimeterRangeText = FormattableString.Invariant(
        $"{BaroMinHpa:0} to {BaroMaxHpa:0} hPa or {BaroMinInHg:0.00} to {BaroMaxInHg:0.00} inches, both PFDs and the standby");

    /// <summary>"1013, 29.91": a typed setting as the set takes it (held to the range), in both units as every aircraft says
    /// an altimeter (<see cref="AltimeterPhrase.BothUnits"/>). Invariant. Pure.</summary>
    internal static string AltimeterWords(double typed)
    {
        double hpa = C680Commands.ClampedHectopascals(typed);
        return AltimeterPhrase.BothUnits((int)Math.Round(hpa, MidpointRounding.AwayFromZero), hpa / AltimeterPhrase.HpaPerInHg);
    }

    /// <summary>Ctrl+B's validator: a setting in the simulator's range, in hPa or inches, or "std". Pure.</summary>
    internal static (bool isValid, string message) ValidateAltimeter(string s)
        => IsStdWord(s) || (Utils.NumberParsing.TryParseTyped(s, out var v) && ((v >= BaroMinInHg && v <= BaroMaxInHg) || (v >= BaroMinHpa && v <= BaroMaxHpa)))
            ? (true, "") : (false, BaroRangeMessage);

    private static bool IsStdWord(string s) => s.Trim().Equals("std", StringComparison.OrdinalIgnoreCase);

    // The rows that read an altimeter (the stock KOHLSMAN SETTING values and STD flags): Ctrl+B says the result, so
    // their settle or change stays quiet (CORE-7).
    private string[]? _altimeterRows;
    private string[] AltimeterRows => _altimeterRows ??= GetVariables()
        .Where(kv => kv.Value.Type == SimVarType.SimVar && kv.Value.Name.StartsWith("KOHLSMAN SETTING", StringComparison.Ordinal))
        .Select(kv => kv.Key).ToArray();

    /// <summary>
    /// Ctrl+B: Enter sets a typed value on both PFDs and the standby; the Standard button (Alt+S, or "std" typed) sets
    /// all three to standard. One line each, "Altimeters set to …" (CORE-7). The window stays open; Escape closes.
    /// </summary>
    private void ShowAltimeterWindow(SimConnectManager sc, ScreenReaderAnnouncer ann, Form parent, HotkeyManager hk)
    {
        if (!sc.IsConnected) { ann.AnnounceImmediate("Not connected to simulator."); return; }
        hk.ExitInputHotkeyMode();   // the mode's own Alt keys would take the window's letter
        const string id = "target:altimeters";
        if (_windows.TryGetValue(id, out var open) && !open.IsDisposed) open.Close();   // a fresh box each time
        void Standard() => ann.AnnounceImmediate(TargetSetLine(AltimetersWhat, ApplyAltimetersStandard(sc)));
        ShowWindow(id, () => new Forms.ValueInputForm("Set Altimeters", AltimetersWhat, AltimeterRangeText, ann, ValidateAltimeter,
            new List<Forms.ToggleButtonDef>
            {
                // No state of its own to show: the one confirmation is the line Standard() speaks.
                new(StandardButtonText, () => "", Standard) { SuppressStateAnnounce = () => true }
            },
            input =>
            {
                if (IsStdWord(input)) Standard();
                else if (Utils.NumberParsing.TryParseTyped(input, out double v)) ann.AnnounceImmediate(TargetSetLine(AltimetersWhat, ApplyAltimeters(v, sc)));
            })
        { ShowCancelButton = false });
    }

    /// <summary>Sets all three altimeters to a typed value and marks their rows said. Returns the words.</summary>
    private string ApplyAltimeters(double typed, SimConnectManager sc)
    {
        RunCommands(C680Commands.AltimetersSetKey, typed, sc);
        MarkAltimetersSpoken();
        return AltimeterWords(typed);
    }

    // The standby's STD flag can land past one grace (live 2026-12-07: 4.7 s after the press), so the mark is renewed once.
    private void MarkAltimetersSpoken()
    {
        MarkSpokenByUs(AltimeterRows);
        After(OwnWriteGraceMs, () => MarkSpokenByUs(AltimeterRows));
    }

    /// <summary>Sets all three altimeters to standard and marks their rows said. Returns the words.</summary>
    private string ApplyAltimetersStandard(SimConnectManager sc)
    {
        RunCommands(C680Commands.AltimetersStdKey, 1, sc);
        MarkAltimetersSpoken();
        return StandardWords;
    }

    private void ShowGtc(bool isMfd, C680Seat.Side seat, ScreenReaderAnnouncer ann, string? openPage = null)
    {
        string id = (isMfd ? "MFD" : "PFD") + (int)seat;
        ShowWindow(id, () => new Forms.Citation680.C680GtcForm(isMfd, seat, ann, _ => { }));
        if (openPage != null && _windows.TryGetValue(id, out var w) && w is Forms.Citation680.C680GtcForm f) f.OpenPageWhenReady(openPage);
    }
}
