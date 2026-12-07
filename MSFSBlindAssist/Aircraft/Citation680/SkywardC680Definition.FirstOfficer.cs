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
}
