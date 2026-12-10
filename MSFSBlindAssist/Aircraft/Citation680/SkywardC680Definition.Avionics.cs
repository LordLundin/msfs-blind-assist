using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Avionics panels: the radio, transponder and baro readouts with direct-set entries beside
/// the two touchscreen windows, the FMS summary rows, and the display reversion buttons.
/// Stock SimVars and stock K: events throughout (the G5000 is the stock G3000 avionics).
/// Not here, and why: the ADF entry (the ADF_COMPLETE_SET BCD encoding is unverified; tune it
/// on the touchscreen), the minimums (no L:var in the package; the touchscreen page owns them)
/// and the next-waypoint ident (a string SimVar the app cannot register). The transponder MODE has no panel
/// control (XPNDR_STATE_SET left TRANSPONDER STATE:1 unchanged live; the touchscreen page sets it); the First
/// Officer writes the SimVar itself (<see cref="FirstOfficerWriteKeys"/>).
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildAvionicsVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---- Pilot Touchscreen (readouts + set entries; the window is Input Ctrl+Shift+R)
        AddSimReadout(v, "C680_COM1_ACT", "COM ACTIVE FREQUENCY:1", "COM 1 Active", "MHz", "F3");
        AddSimReadout(v, "C680_COM1_STBY", "COM STANDBY FREQUENCY:1", "COM 1 Standby", "MHz", "F3");
        AddSimReadout(v, "C680_COM2_ACT", "COM ACTIVE FREQUENCY:2", "COM 2 Active", "MHz", "F3");
        AddSimReadout(v, "C680_COM2_STBY", "COM STANDBY FREQUENCY:2", "COM 2 Standby", "MHz", "F3");
        AddSimReadout(v, "C680_NAV1_ACT", "NAV ACTIVE FREQUENCY:1", "NAV 1 Active", "MHz", "F2");
        AddSimReadout(v, "C680_NAV2_ACT", "NAV ACTIVE FREQUENCY:2", "NAV 2 Active", "MHz", "F2");
        AddSimReadout(v, "C680_ADF_ACT", "ADF ACTIVE FREQUENCY:1", "ADF Active kHz", "KHz", "F1");
        AddSimReadout(v, "C680_XPDR_CODE", "TRANSPONDER CODE:1", "Squawk", "BCO16", "F0");
        AddStateReadout(v, "C680_XPDR_STATE", "TRANSPONDER STATE:1", "Transponder Mode",
            new Dictionary<double, string> { [0] = "Off", [1] = "Standby", [2] = "Test", [3] = "On", [4] = "Alt", [5] = "Ground" }, simvar: true, units: "enum");
        AddSimReadout(v, "C680_BARO_1", "KOHLSMAN SETTING MB:1", "Pilot Baro", "millibars", "F0");
        AddSimReadout(v, "C680_BARO_2", "KOHLSMAN SETTING MB:2", "Copilot Baro", "millibars", "F0");
        AddTyped(v, "C680_COM1_STBY_SET", "COM 1 Standby", "MHz", currentKey: "C680_COM1_STBY");
        AddTyped(v, "C680_COM2_STBY_SET", "COM 2 Standby", "MHz", currentKey: "C680_COM2_STBY");
        AddButton(v, "C680_COM1_SWAP", "COM 1 Swap");
        AddButton(v, "C680_COM2_SWAP", "COM 2 Swap");
        AddTyped(v, "C680_NAV1_SET", "NAV 1 Active", "MHz", currentKey: "C680_NAV1_ACT");
        AddTyped(v, "C680_NAV2_SET", "NAV 2 Active", "MHz", currentKey: "C680_NAV2_ACT");
        AddTyped(v, "C680_XPDR_SET", "Squawk", "code", currentKey: "C680_XPDR_CODE");
        AddTyped(v, "C680_BARO_SET", "Both Baros", "millibars or inHg", currentKey: "C680_BARO_1");
        AddButton(v, "C680_BARO_STD", "Both Baros to Standard");

        // ---- MFD Touchscreen (FMS summary rows; the window is Input Shift+M)
        AddSimReadout(v, "C680_FMS_DIST", "GPS WP DISTANCE", "Distance to Next Waypoint", "nautical miles", "F1");
        AddSimReadout(v, "C680_FMS_ETE", "GPS WP ETE", "Time to Next Waypoint", "seconds", "F0");
        AddSimReadout(v, "C680_FMS_DEST_ETE", "GPS ETE", "Time to Destination", "seconds", "F0");
        // No "Flight Plan" row: the stock GPS IS ACTIVE FLIGHT PLAN read 0 with a plan loaded over ACARS and flown on LNAV
        // (live 2026-12-10); whether there is a plan is the FMS's own answer on the MFD view (C680Destination.HasPlan).
        AddSimReadout(v, "C680_FMS_GS", "GPS GROUND SPEED", "Ground Speed", "knots", "F0");

        // ---- Displays

        // A frequency, the squawk or a baro set anywhere (a typed field, the touchscreen, SayIntentions, a hardware
        // panel, the G3000 tuning a NAV radio for an approach) speaks once it has settled ([C680-45]). The touchscreen
        // window reads back its own change, so inside its read-back these stay quiet.
        foreach (var k in new[] { "C680_COM1_ACT", "C680_COM1_STBY", "C680_COM2_ACT", "C680_COM2_STBY", "C680_NAV1_ACT", "C680_NAV2_ACT",
            "C680_XPDR_CODE", "C680_BARO_1", "C680_BARO_2" })
            Settle(v, k, touchscreen: true);
        Speak(v, "C680_XPDR_STATE");   // set on the touchscreen; the CAS says only STANDBY, never Alt or On
        foreach (var k in new[] { "C680_FMS_DIST", "C680_FMS_ETE", "C680_FMS_DEST_ETE" })
            Cache(v, k);
        // The swaps' result is the new active frequency, which speaks ([C680-25]).
        ConfirmedBy(v, "C680_COM1_SWAP", "C680_COM1_ACT");
        ConfirmedBy(v, "C680_COM2_SWAP", "C680_COM2_ACT");
        return v;
    }

    // The radio, transponder and baro writes are built in C680Commands ([C680-1]).

    /// <summary>The surroundings window tunes COM 1 and says the result itself: COM 1's settled rows stay quiet ([C680-45]).</summary>
    public override void NoteCom1TunedByApp() => MarkSpokenByUs("C680_COM1_ACT", "C680_COM1_STBY");

    /// <summary>
    /// A PFD course as the row and its settle show it: "012", or "not set" while the source holds no course. On the FMS
    /// the rows read GPS OBS VALUE, which nothing writes before the first course-knob press and which reads uninitialised
    /// until then (3.99988e252 measured 2026-12-06); Working Title guards the same SimVar the same way (garminsdk.js:
    /// <c>obsCourse &lt; 0 || obsCourse &gt; 360</c>). Invariant culture. Pure.
    /// </summary>
    internal static string CourseWords(double course)
        => double.IsNaN(course) || course < 0 || course > 360
            ? "not set"
            : course.ToString("000", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Renders the BCD squawk, the ETE seconds and the PFD courses; false for anything else.</summary>
    private static bool TryAvionicsDisplay(string varKey, double value, out string displayText)
    {
        switch (varKey)
        {
            case CourseLeftKey:
            case CourseRightKey:
                displayText = CourseWords(value);
                return true;
            case "C680_XPDR_CODE":
                displayText = ((int)Math.Round(value)).ToString("X4");
                return true;
            case "C680_FMS_ETE":
            case "C680_FMS_DEST_ETE":
            {
                if (value <= 0) { displayText = "--"; return true; }
                var t = TimeSpan.FromSeconds(value);
                displayText = t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}" : $"{t.Minutes} min";
                return true;
            }
        }
        displayText = string.Empty;
        return false;
    }
}
