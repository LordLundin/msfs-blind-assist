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

    private void StartDevServer() => DevServer.TryStart(this);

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

    void IDevHost.RequestVariable(string key) => simConnectManager?.RequestVariable(key, forceUpdate: true);

    void IDevHost.TriggerHotkey(HotkeyAction action) =>
        OnHotkeyTriggered(hotkeyManager, new HotkeyEventArgs { Action = action });

    object IDevHost.EvalGlobals =>
        _devEvalGlobals ??= new DevEvalGlobals(this, () => simConnectManager, () => currentAircraft, () => announcer);
}
