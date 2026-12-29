using System.Globalization;
using System.Text;
using MSFSBlindAssist.Dev;
using MSFSBlindAssist.Hotkeys;

namespace MSFSBlindAssist;

/// <summary>
/// MainForm's side of the developer server (Dev/DevServer): what it may read and do in the app.
/// The server starts only in a Debug build that has it switched on; see docs/dev-server.md.
/// </summary>
public partial class MainForm : IDevHost
{
    private DevEvalGlobals? _devEvalGlobals;

    private void StartDevServer()
    {
        DevServer.TryStart(this);
        if (DevServer.IsRunning) AddDeveloperMenu();
    }

    /// <summary>
    /// A Developer menu, only while the server runs, with a Speech toggle: the same switch as
    /// POST /quiet, so speech can be turned back on without the command line.
    /// </summary>
    private void AddDeveloperMenu()
    {
        var speech = new ToolStripMenuItem("&Speech") { CheckOnClick = true, Checked = !Accessibility.DevSpeechTap.Muted };
        speech.Click += (_, _) => SetDevSpeech(speech.Checked);
        var developer = new ToolStripMenuItem("&Developer");
        developer.DropDownItems.Add(speech);
        // /quiet can change it while the menu is closed; show the live state each time it opens.
        developer.DropDownOpening += (_, _) => speech.Checked = !Accessibility.DevSpeechTap.Muted;
        menuStrip.Items.Add(developer);
    }

    /// <summary>
    /// The menu closes on the click, so the reader never says the new state: speak it, before
    /// muting or after unmuting, so it is heard either way.
    /// </summary>
    private void SetDevSpeech(bool on)
    {
        if (on) Accessibility.DevSpeechTap.Muted = false;
        announcer?.AnnounceImmediate(on ? "Speech on" : "Speech off, still recorded for the dev server");
        if (!on) Accessibility.DevSpeechTap.Muted = true;
    }

    Control IDevHost.Ui => this;

    string IDevHost.DescribeState()
    {
        var sb = new StringBuilder();
        sb.Append("version: ").Append(Services.AppVersion.DisplayString).Append('\n');
        sb.Append("aircraft: ").Append(currentAircraft?.AircraftCode ?? "(none)")
          .Append(" (").Append(currentAircraft?.AircraftName ?? "").Append(")\n");
        if (simConnectManager != null)
        {
            sb.Append("simconnect: ").Append(simConnectManager.IsConnected ? "connected" : "not connected")
              .Append(simConnectManager.IsFullyConnected ? ", aircraft detected" : "")
              .Append(", calc path ").Append(simConnectManager.CalcPathVerified ? "verified" : "not verified").Append('\n');
            if (simConnectManager.LastKnownPosition is { } p)
                sb.Append("position: ").Append(p.Latitude.ToString("F5", CultureInfo.InvariantCulture)).Append(", ")
                  .Append(p.Longitude.ToString("F5", CultureInfo.InvariantCulture)).Append('\n');
        }
        sb.Append("announcer: ").Append(announcer?.Suppressed == true ? "suppressed (grace period)" : "live")
          .Append(Accessibility.DevSpeechTap.Muted ? ", quiet (recording only)" : "").Append('\n');
        sb.Append("hotkey mode: output ").Append(hotkeyManager?.IsOutputHotkeyModeActive == true ? "on" : "off")
          .Append(", input ").Append(hotkeyManager?.IsInputHotkeyModeActive == true ? "on" : "off").Append('\n');
        return sb.ToString();
    }

    IReadOnlyDictionary<string, SimConnect.SimVarDefinition> IDevHost.Variables =>
        (IReadOnlyDictionary<string, SimConnect.SimVarDefinition>?)currentAircraft?.GetVariables()
        ?? new Dictionary<string, SimConnect.SimVarDefinition>();

    double? IDevHost.CachedValue(string key) => simConnectManager?.GetCachedVariableValue(key);

    Task<double?> IDevHost.ReadFreshAsync(string key, int timeoutMs) =>
        simConnectManager?.ReadFreshAsync(key, timeoutMs) ?? Task.FromResult<double?>(null);

    string? IDevHost.PanelText(string key, SimConnect.SimVarDefinition def, double value) =>
        currentAircraft == null ? null : FormatPanelDisplayValue(key, def, value);

    IReadOnlyList<string> IDevHost.PanelsShowing(string key) =>
        currentAircraft == null ? Array.Empty<string>()
            : GetPanelDisplayVarsCached().Where(kv => kv.Value.Contains(key)).Select(kv => kv.Key)
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToList();

    string? IDevHost.ShowDisplayPanel(string panel)
    {
        if (currentAircraft == null || simConnectManager == null) return "no aircraft or no SimConnect";
        var displays = GetPanelDisplayVarsCached();
        string? match = displays.Keys.FirstOrDefault(k => k.Equals(panel, StringComparison.OrdinalIgnoreCase));
        if (match == null) return "no display panel named " + panel + "; display panels: " + string.Join(", ", displays.Keys);
        currentAircraft.OnDisplayPanelShown(match, simConnectManager);
        return null;
    }

    Task<double?> IDevHost.ReadInUnitAsync(string simVarName, string unit, int timeoutMs) =>
        simConnectManager?.ReadInUnitAsync(simVarName, unit, timeoutMs) ?? Task.FromResult<double?>(null);

    string? IDevHost.WriteLVar(string lvarName, double value, string unit, DevLVarWrite via)
    {
        var sim = simConnectManager;
        if (sim == null || !sim.IsConnected) return "not connected to the simulator";
        switch (via)
        {
            case DevLVarWrite.Calc:
                if (!sim.CanExecuteCalculatorCode) return "no MobiFlight calculator path; try via=def";
                // Unique per call: MobiFlight drops a string identical to the one before ([SIM-17]),
                // and writing the same test value twice is a normal check.
                sim.ExecuteCalculatorCodeUnique(DevVarText.CalcWrite(lvarName, value, unit));
                return null;
            case DevLVarWrite.DataDef:
                sim.SetSimVar(lvarName, value, unit);
                return null;
            default:
                // SetLVar adds the L: itself and writes in "number".
                sim.SetLVar(lvarName[2..], value);
                return null;
        }
    }

    void IDevHost.TriggerHotkey(HotkeyAction action) =>
        OnHotkeyTriggered(hotkeyManager, new HotkeyEventArgs { Action = action });

    /// <summary>
    /// Why a /ui action sent now would be lost, or null when the main form's panel is ready.
    /// Opening a panel (PanelsListBox_SelectedIndexChanged) only starts <c>_panelLoadTimer</c>
    /// (the panel-list debounce); its tick builds the new controls in a BeginInvoke with
    /// <c>_buildingPanel</c> set, and clears that flag on a one-shot timer after the build. Until
    /// then the window still shows the old panel's controls, and every panel combo's
    /// SelectionChangeCommitted handler returns early on <c>_buildingPanel</c>: the combo shows
    /// the pick, nothing reaches the sim.
    /// </summary>
    string? IDevHost.UiNotReady =>
        _pendingPanelLoad != null || _panelLoadTimer?.Enabled == true
            ? string.Create(CultureInfo.InvariantCulture, $"the \"{_pendingPanelLoad ?? currentPanel}\" panel waits out the {_panelLoadTimer?.Interval ?? 0} ms panel-list debounce; its controls are not built yet")
            : _buildingPanel
                ? $"the \"{currentPanel}\" panel is still building; its combos ignore changes until the build settles"
                : null;

    Services.ICameraViewIo? IDevHost.Camera => simConnectManager?.IsConnected == true ? simConnectManager : null;

    object IDevHost.EvalGlobals =>
        _devEvalGlobals ??= new DevEvalGlobals(this, () => simConnectManager, () => currentAircraft, () => announcer);
}
