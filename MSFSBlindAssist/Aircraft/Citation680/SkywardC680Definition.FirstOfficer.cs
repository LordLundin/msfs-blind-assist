using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// What the First Officer and the universal automation need from the definition: the running simulator (a
/// per-simulator control's own key), the echo mark of a write the First Officer made, and the autopilot hooks.
/// </summary>
public partial class SkywardC680Definition
{
    /// <summary>The simulator the aircraft runs in (Unknown as 2024), for a reader choosing a per-simulator key.</summary>
    public C680Sim RunningSim => Sim;

    /// <summary>
    /// The running simulator's key of a control or status row: the row's own pair in
    /// <see cref="C680ElectricalSources"/> ([C680-18]), the key itself for a row both simulators share.
    /// </summary>
    public string SimKey(string fs2024Key)
    {
        if (Sim != C680Sim.Fs2020) return fs2024Key;
        foreach (var row in C680ElectricalSources.Switches.Concat(C680ElectricalSources.Electrical).Concat(C680ElectricalSources.Apu))
            if (row.Fs2024 == fs2024Key && row.Fs2020 != null) return row.Fs2020;
        return fs2024Key;
    }

    /// <summary>
    /// MainForm's echo mark (<c>SuppressUiEcho</c>), set when the C680 becomes the current aircraft: the First
    /// Officer marks a write with it so the row's change is not spoken beside the step that made it (CORE-7).
    /// </summary>
    public Action<string, double>? UiEchoMark { get; set; }

    /// <summary>"Autopilot (above 400 feet AGL)", the aircraft's own After Takeoff/Climb line (FO-17).</summary>
    public const int AutopilotMinimumEngageHeightFt = 400;

    public override int MinimumAutopilotEngageAltitudeAgl => AutopilotMinimumEngageHeightFt;

    /// <summary>The AP button's own write ([C680-1]): on only, never a toggle.</summary>
    public override void EngageAutopilot(SimConnectManager simConnect) => RunCommands("C680_AP_MASTER", 1, simConnect);

    /// <summary>AUTOPILOT MASTER from the cache; null until it has been delivered (FO-18).</summary>
    public override bool? IsAutopilotEngaged(SimConnectManager simConnect)
        => simConnect.GetCachedVariableValue("C680_AP_MASTER") is { } v ? v >= 0.5 : null;

    /// <summary>
    /// The touchscreen items the First Officer sets without the touchscreen: write-only rows on no panel, so the pilot's
    /// own page is never pressed or moved. NAV lights and the transponder mode are sim writes (<see cref="C680Commands"/>);
    /// the traffic mode and the radar are avionics settings sent over the MFD view (<see cref="C680AvionicsSettings"/>).
    /// </summary>
    public static readonly IReadOnlyList<string> FirstOfficerWriteKeys = new[]
    {
        "C680_FO_NAV_LIGHTS", "C680_FO_XPDR_MODE", C680AvionicsSettings.TrafficModeKey, C680AvionicsSettings.RadarKey,
    };

    private static Dictionary<string, SimVarDefinition> BuildFirstOfficerVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();
        // readBack: the row that reads the write back (CurrentValueSourceKey), kept quiet for the First Officer's write.
        void WriteOnly(string key, string display, string readBack = "") => v[key] = new SimVarDefinition
        {
            Name = key, DisplayName = display, Type = SimVarType.LVar, Units = "number",
            UpdateFrequency = UpdateFrequency.Never, IsAnnounced = false, CurrentValueSourceKey = readBack,
        };
        WriteOnly("C680_FO_NAV_LIGHTS", "Navigation Lights (First Officer)");
        WriteOnly("C680_FO_XPDR_MODE", "Transponder Mode (First Officer)", readBack: "C680_XPDR_STATE");
        WriteOnly(C680AvionicsSettings.TrafficModeKey, "Traffic Mode (First Officer)");
        WriteOnly(C680AvionicsSettings.RadarKey, "Weather Radar (First Officer)");
        return v;
    }

    /// <summary>
    /// The row that reads a write back, as the definition declares it (<see cref="SimVarDefinition.CurrentValueSourceKey"/>:
    /// a typed field's current value, a First Officer write's own row), for the running simulator; null for none.
    /// </summary>
    internal string? ReadBackRowOf(string writeKey)
        => GetVariables().TryGetValue(writeKey, out var def) && def.CurrentValueSourceKey is { Length: > 0 } row
           && GetVariables().ContainsKey(row) ? SimKey(row) : null;

    /// <summary>
    /// A First Officer write is said once, by the step (CORE-7): the row that reads it back stays quiet for it, as the
    /// typed pitch trim's call-out does (<see cref="NoteTypedPitchTrim"/>). A settled reading (a trim, the squawk) is
    /// marked said now and again once the grace has run, since its travel can outlast one grace; any other announced row
    /// (the transponder mode) is marked in MainForm's echo window with the value written. Returns the row, null for none.
    /// </summary>
    public string? NoteFirstOfficerWrite(string writeKey, double value)
    {
        if (ReadBackRowOf(writeKey) is not { } row) return null;
        if (SettledReadouts.ContainsKey(row))
        {
            MarkSpokenByUs(row);
            After(OwnWriteGraceMs, () => MarkSpokenByUs(row));
        }
        else UiEchoMark?.Invoke(row, value);
        return row;
    }

    // A First Officer write: sent and nothing said, the step's narration is the one voice (FOC-1).
    private bool HandleFirstOfficerWrite(string varKey, double value, SimConnectManager simConnect)
    {
        if (C680AvionicsSettings.Handles(varKey))
        {
            var settings = C680AvionicsSettings.For(varKey, value);
            if (settings.Count == 0) return false;
            string script = C680AvionicsSettings.Script(settings, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
            _ = SendAvionicsSettingsAsync(varKey, script);
            return true;
        }
        return RunCommands(varKey, value, simConnect).Count > 0;
    }

    private async Task SendAvionicsSettingsAsync(string varKey, string script)
    {
        string result = await MfdClient.InvokeAsync(script);
        if (result.Length == 0)
            Utils.Logging.Log.Warn("C680", $"{varKey}: the MFD view did not take the avionics setting (not connected?)");
    }
}
