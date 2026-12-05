using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// The autopilot's flight mode annunciator (FMA): its Ctrl+M row "FMA Changes" and the readable
/// "Flight Mode Annunciator" row on the Autopilot panel. The speech is <see cref="C680FmaMonitor"/>'s,
/// which <see cref="Start"/> hangs on the one MFD client.
/// </summary>
public partial class SkywardC680Definition
{
    private const string FmaMuteKey = "C680_FMA", FmaStateKey = "C680_FMA_STATE";

    private static Dictionary<string, SimVarDefinition> BuildFmaVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>
        {
            // Never fed by the sim (its Name is its own key): it exists to carry the mute, like the CAS rows.
            [FmaMuteKey] = new SimVarDefinition
            {
                Name = FmaMuteKey, DisplayName = "FMA Changes", Type = SimVarType.LVar, Units = "number",
                UpdateFrequency = UpdateFrequency.Continuous, IsAnnounced = true, ExcludeFromBatch = true,
                ValueDescriptions = new Dictionary<double, string> { [0] = "Quiet", [1] = "Changed" }
            }
        };
        AddDerived(v, FmaStateKey, "Flight Mode Annunciator");
        return v;
    }

    private static bool IsFmaPseudoVariable(string key) => key == FmaMuteKey;

    /// <summary>The Ctrl+M row "FMA Changes" is unticked.</summary>
    public bool IsFmaMuted => Settings.SettingsManager.Current.C680DisabledMonitorVariablesSet.Contains(FmaMuteKey);

    /// <summary>The whole FMA as the PFD shows it now, for the readable row and the Ctrl+P window.</summary>
    public string FmaStateLine => _fmaMonitor?.StateLine ?? "FMA not available";

    /// <summary>
    /// The mode rows the FMA speaks for (CORE-7: a mode change is said once). While the FMA is read and
    /// "FMA Changes" is on, these rows stay readable (panel, Ctrl+P) but do not announce: the FMA line that
    /// follows a press ("HDG") is its confirmation, and a mode that changes by itself is the FMA's too. With
    /// the FMA muted or unreadable they announce as before, so modes are never silent. AP, YD, FD and the
    /// autothrottle's status are not here: the FMA line never carries them.
    /// </summary>
    internal static readonly IReadOnlySet<string> FmaModeRows = new HashSet<string>(StringComparer.Ordinal)
    {
        "C680_AP_HDG", "C680_AP_NAV", "C680_AP_APR", "C680_AP_BC", "C680_AP_ALT", "C680_AP_VS", "C680_AP_FLC",
        "C680_AP_VNAV_STATE", "C680_AP_GS_ARMED", "C680_AP_GS",
    };

    /// <summary>Whether a row's change is announced by the generic path. Pure, for the tests.</summary>
    internal static bool RowAnnounces(string key, bool fmaReading, bool fmaMuted)
        => !FmaModeRows.Contains(key) || !fmaReading || fmaMuted;

    private bool FmaSpeaksFor(string key) => !RowAnnounces(key, _fmaMonitor?.IsReading == true, IsFmaMuted);

    private bool TryFmaDisplay(string varKey, out string displayText)
    {
        displayText = varKey == FmaStateKey ? FmaStateLine : string.Empty;
        return varKey == FmaStateKey;
    }
}
