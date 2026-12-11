using MSFSBlindAssist.Accessibility;
using MSFSBlindAssist.SimConnect;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>
/// Pedestal: thrust levers and reversers, flaps / speedbrake / trims, gear and brakes, the
/// flight-control handles, the yoke buttons and the passenger signs and cabin lights.
/// The speedbrake lever, park brake, gear lever, control lock and signs are the vendor's own
/// L:vars (its plugin drives the stock systems from them); flaps and trims are the stock
/// handles on stock events. Owner's rule: nothing here moves the gear on the ground — the
/// gear write is refused, out loud, while SIM ON GROUND is true.
/// Live 2026-09-10: the signs and cabin overhead light L:vars stuck and LIGHT CABIN followed;
/// the stock CABIN SEATBELTS ALERT SWITCH is NOT mirrored (stays 0 with the sign on).
/// Not exposed: the passenger briefing (five per-language trigger L:vars, not a selector). The trims read as the EIS
/// TRIM gauge does, with its takeoff band (<see cref="C680Trim"/>, [C680-49]).
/// </summary>
public partial class SkywardC680Definition
{
    private static Dictionary<string, SimVarDefinition> BuildPedestalVariables()
    {
        var v = new Dictionary<string, SimVarDefinition>();

        // ---- Thrust and Autothrottle (the AT and AT DISC buttons live on the Autopilot panel)
        AddSimReadout(v, "C680_THR_L", "GENERAL ENG THROTTLE LEVER POSITION:1", "Left Thrust Lever", "percent", "F0");
        AddSimReadout(v, "C680_THR_R", "GENERAL ENG THROTTLE LEVER POSITION:2", "Right Thrust Lever", "percent", "F0");
        AddTyped(v, "C680_THR_SET", "Both Thrust Levers", "percent", currentKey: "C680_THR_L");
        AddTyped(v, "C680_THR_L_SET", "Left Thrust Lever", "percent", currentKey: "C680_THR_L");
        AddTyped(v, "C680_THR_R_SET", "Right Thrust Lever", "percent", currentKey: "C680_THR_R");
        // The reverse levers are the thrust levers below idle (-10 % idle reverse, -30 % the stop).
        var reverse = new Dictionary<double, string> { [0] = "Stowed", [1] = "Idle reverse", [2] = "Maximum reverse" };
        AddSimState(v, "C680_REV_L", "GENERAL ENG THROTTLE LEVER POSITION:1", "Left Thrust Reverser Lever", new(reverse), "percent");
        AddSimState(v, "C680_REV_R", "GENERAL ENG THROTTLE LEVER POSITION:2", "Right Thrust Reverser Lever", new(reverse), "percent");
        foreach (var k in new[] { "C680_REV_L", "C680_REV_R" })
        {
            v[k].ValueToDescriptionKey = C680Commands.ReverserKey;
            // The pilot's own lever: every forward-thrust movement would otherwise re-announce "Stowed".
            v[k].UpdateFrequency = UpdateFrequency.OnRequest;
            v[k].IsAnnounced = false;
        }
        // The reverser doors as the vendor's hydraulic model moves them (SovereignMfdPlugins.js: -1 overstowed, 0 stowed,
        // 100 deployed), which the EIS's T/R DEPLOY reads and SOV_Logic.xml animates the doors from; the stock nozzle
        // percent is not what the cockpit shows. Spoken once settled: "Left Reverser: Deployed" ([C680-48]).
        AddReadout(v, "C680_REV_L_DOOR", "SW_SOV_LH_THRUST_REV_ASSY", "Left Reverser", "number", "F0");
        AddReadout(v, "C680_REV_R_DOOR", "SW_SOV_RH_THRUST_REV_ASSY", "Right Reverser", "number", "F0");
        Settle(v, "C680_REV_L_DOOR");
        Settle(v, "C680_REV_R_DOOR");
        AddSwitch(v, "C680_AT_LOCK", "SW_SOV_CONFIG_LOCK_THROTTLE_ON_AT", "Lock Throttle On Autothrottle");
        AddSimReadout(v, "C680_N1_TGT_L", "TURB ENG N1:1", "Left N1", "percent", "F1");
        AddSimReadout(v, "C680_N1_TGT_R", "TURB ENG N1:2", "Right N1", "percent", "F1");

        // ---- Flaps, Speedbrakes and Trim (stock flap lever, 0 Up / 1 / 2 / 3 Full; the speedbrake lever is the vendor's percent L:var)
        AddSimState(v, "C680_FLAPS", "FLAPS HANDLE INDEX", "Flap Selector",
            new Dictionary<double, string> { [0] = "Up", [1] = "1", [2] = "2", [3] = "Full" });
        // The slider speaks only its number, so the unit is in the name, as "APU RPM Percent" has it.
        AddKnob(v, "C680_SPEEDBRAKE", "SW_SOV_HANDLING_SPOILER_LEVER", "SPEEDBRAKE Lever Percent");
        AddButton(v, "C680_FLAPS_RESET", "Flaps Reset Button (hold)");
        AddButton(v, "C680_TRIM_NU", "Pitch Trim Nose Up");
        AddButton(v, "C680_TRIM_ND", "Pitch Trim Nose Down");
        AddButton(v, "C680_TRIM_AIL_L", "Aileron Trim Left");
        AddButton(v, "C680_TRIM_AIL_R", "Aileron Trim Right");
        AddButton(v, "C680_TRIM_RUD_L", "Rudder Trim Left");
        AddButton(v, "C680_TRIM_RUD_R", "Rudder Trim Right");
        AddTyped(v, "C680_TRIM_PITCH_SET", "Pitch Trim", "degrees", currentKey: ElevatorTrimKey);        AddTyped(v, "C680_TRIM_AIL_SET", "Aileron Trim", "percent", currentKey: "C680_TRIM_AIL");
        AddTyped(v, "C680_TRIM_RUD_SET", "Rudder Trim", "percent", currentKey: "C680_TRIM_RUD");
        AddSwitch(v, "C680_SEC_TRIM_COVER", "HANDLING_Push_ElevatorTrim_Secondary_Cover", "Secondary Trim Cover", "Closed", "Open");
        AddSwitch(v, "C680_SEC_TRIM", "SW_SOV_HANDLING_Push_ElevatorTrim_Secondary", "Secondary Pitch Trim");
        AddSimReadout(v, "C680_FLAP_DEG", "TRAILING EDGE FLAPS LEFT ANGLE", "Flap Angle", "degrees", "F0");
        // The speedbrakes as they deploy: the plugin drives the stock handle from its hydraulic model (no travel without
        // pressure), and every source moves it (the panel lever, a joystick's SPOILERS events, the cockpit lever); the lever
        // L:var is no reading of it (K:SPOILERS_ON took this row to 100 and the L:var to 1, measured 2026-12-07). Spoken once
        // settled, as the flaps are said:
        // "Speedbrakes: 50 percent" / "Retracted" (SpeedbrakeWords, [C680-45]).
        AddSimReadout(v, "C680_SPOILER", "SPOILERS HANDLE POSITION", "Speedbrakes", "percent", "F0");
        Settle(v, "C680_SPOILER");
        // The Pitch Trim row is the base class's ElevatorTrimKey (ELEVATOR TRIM POSITION, degrees; VAR-7), shown as the
        // EIS TRIM gauge reads it, "3.4 nose up" (TryTrimDisplay, [C680-49]).
        AddSimReadout(v, "C680_TRIM_AIL", "AILERON TRIM PCT", "Aileron Trim", "percent", "F1");
        AddSimReadout(v, "C680_TRIM_RUD", "RUDDER TRIM PCT", "Rudder Trim", "percent", "F1");
        // The aileron and rudder trims speak where they come to rest, so the trim buttons read back ([C680-45]).
        Settle(v, "C680_TRIM_AIL");
        Settle(v, "C680_TRIM_RUD");
        foreach (var side in new[] { "_L", "_R" })
        {
            ConfirmedBy(v, "C680_TRIM_AIL" + side, "C680_TRIM_AIL");
            ConfirmedBy(v, "C680_TRIM_RUD" + side, "C680_TRIM_RUD");
        }

        // ---- Gear and Brakes (the vendor's lever L:var; the plugin moves the gear)
        AddSelector(v, "C680_GEAR", "SW_SOV_LANDING_GEAR_LEVER", "Landing Gear Handle", new[] { "Up", "Down" });
        // The handle only, as the cockpit click; never brake input ([C680-23]).
        AddSwitch(v, "C680_PARK_BRAKE", "SW_SOV_PARKING_BRAKE", "PARK BRAKE", "Released", "Set");
        AddButton(v, "C680_EMER_BRAKE", "EMER BRAKE Handle (pull)");
        AddSwitch(v, "C680_GRAV_GEAR_MAIN", "SW_SOV_HANDLING_Gravity_Gear_Main_1", "Gravity Gear Main Handle", "Stowed", "Pulled");
        AddSwitch(v, "C680_GRAV_GEAR_NOSE", "SW_SOV_HANDLING_Gravity_Gear_Nose_1", "Gravity Gear Nose Handle", "Stowed", "Pulled");
        AddSwitch(v, "C680_GEAR_BLOWDOWN", "SW_SOV_HANDLING_GEAR_BLOWDOWN", "Nitrogen Blowdown Handle", "Stowed", "Pulled");
        AddSimReadout(v, "C680_GEAR_C", "GEAR CENTER POSITION", "Nose Gear", "percent", "F0");
        AddSimReadout(v, "C680_GEAR_L", "GEAR LEFT POSITION", "Left Gear", "percent", "F0");
        AddSimReadout(v, "C680_GEAR_R", "GEAR RIGHT POSITION", "Right Gear", "percent", "F0");
        AddFlag(v, "C680_GEAR_LOCK_C", "SW_SOV_HANDLING_GEAR_LOCKED:1", "Nose Gear Lock", "Not locked", "Locked");
        AddFlag(v, "C680_GEAR_LOCK_L", "SW_SOV_HANDLING_GEAR_LOCKED:2", "Left Gear Lock", "Not locked", "Locked");
        AddFlag(v, "C680_GEAR_LOCK_R", "SW_SOV_HANDLING_GEAR_LOCKED:3", "Right Gear Lock", "Not locked", "Locked");
        AddFlag(v, "C680_GEAR_POWER", "SW_SOV_HANDLING_GEAR_POWER_ON", "Gear Power", "Off", "On");
        // The sim's own state of whether the brakes hold: the plugin sets it when the handle latched with pressure (or chocks), never from the handle alone ([C680-23]).
        AddFlag(v, "C680_PARK_BRAKE_STATE", "BRAKE PARKING POSITION", "Parking Brake Holding", "Released", "Held", simvar: true);
        // A different circuit in each simulator (C680ElectricalSources.AntiSkidCircuit); C680SwitchMirror copies the running sim's into the L:var.
        AddFlag(v, "C680_ANTISKID", C680SwitchMirror.AntiSkid, "Anti-Skid Circuit", "Off", "On");
        // The ground row is the base class's SIM_ON_GROUND ("Ground State"), never a second batched SIM ON GROUND (VAR-7, [C680-22]).

        // ---- Flight Controls
        AddSwitch(v, "C680_CONTROL_LOCK", "SW_SOV_CONTROL_LOCK", "Control Lock", "Off", "On");
        AddSwitch(v, "C680_RUDDER_BIAS_COVER", "HANDLING_Push_RudderBias_Cover", "Rudder Bias Cover", "Closed", "Open");
        AddSwitch(v, "C680_RUDDER_BIAS", "HANDLING_Push_RudderBias", "Rudder Bias");
        AddSelector(v, "C680_CSF_DISC", "SW_SOV_CSF_Disconnect", "Control Disconnect Handle", new[] { "Connected", "Pulled 1", "Pulled 2", "Pulled 3" });
        AddSwitch(v, "C680_TILLER", "SW_SOV_USE_TILLER_AXIS", "Separate Tiller Axis");
        AddFlag(v, "C680_RB_POWERED", "SW_SOV_RUDDER_BIAS_IS_POWERED", "Rudder Bias Power", "Off", "On");
        AddFlag(v, "C680_AIL_DISC", "Skyward_Ailerons_Disconnected", "Ailerons", "Connected", "Disconnected");
        AddFlag(v, "C680_ELEV_DISC", "Skyward_Elevator_L_Disconnected", "Elevators", "Connected", "Disconnected");
        Speak(v, "C680_AIL_DISC");    // the Control Disconnect Handle's result
        Speak(v, "C680_ELEV_DISC");
        AddFlag(v, "C680_SHAKER_L", "SW_SOV_HANDLING_STICKSHAKER_L", "Left Stick Shaker", "Off", "Active");
        AddFlag(v, "C680_SHAKER_R", "SW_SOV_HANDLING_STICKSHAKER_R", "Right Stick Shaker", "Off", "Active");
        // The aircraft's own stall warning: the shakers and their sound (sound.xml's "shaker" on these L:vars) follow
        // the vendor's stall-warning computers (SovereignMfdPlugins.js). Spoken by AnnounceStallWarning, read every frame
        // the value changes: the warning can last half a second, which the 1 Hz batch misses.
        foreach (var shaker in StallWarningKeys) ReadEveryFrame(v, shaker);
        AddFlag(v, "C680_OVERSPEED", "SW_SOV_OVERSPEED", "Overspeed", "No", "Yes");

        // ---- Yoke
        AddButton(v, "C680_IDENT", "IDENT Button");
        AddSwitch(v, "C680_MIC_L", "INSTRUMENT_Push_Microphone_1", "Left MIC Button");
        AddSwitch(v, "C680_MIC_R", "INSTRUMENT_Push_Microphone_2", "Right MIC Button");
        AddButton(v, "C680_COM1_121", "COM 1 121.5 Button", "Tunes COM 1 to 121.5; press again for the frequency it replaced.");
        AddButton(v, "C680_COM2_121", "COM 2 121.5 Button", "Tunes COM 2 to 121.5; press again for the frequency it replaced.");
        // The active frequency the press tunes speaks ([C680-25]; the row is the Avionics panel's).
        ConfirmedBy(v, "C680_COM1_121", "C680_COM1_ACT");
        ConfirmedBy(v, "C680_COM2_121", "C680_COM2_ACT");
        AddFlag(v, "C680_GEAR_SOLENOID", "SW_SOV_SOLENOID_ENERGIZED", "Gear Anti-Retraction Solenoid", "Locked (on ground)", "Released");
        Cache(v, "C680_GEAR_SOLENOID");
        AddFlag(v, "C680_WHO_FLIES", "SW_SOV_Pilot_CoPilot_Control", "Control Seat", "Pilot", "Copilot");

        // ---- Passenger Signs and Cabin (checklist: SEAT BELTS and PAX SAFETY buttons)
        AddSwitch(v, "C680_SEAT_BELTS", "SW_SOV_PASSENGER_SEAT_BELT", "SEAT BELTS Button");
        AddSwitch(v, "C680_PAX_SAFETY", "SW_SOV_PASSENGER_SAFETY_PUSH", "PAX SAFETY Button");
        AddSwitch(v, "C680_CABIN_OVERHEAD", "SW_SOV_LIGHT_OVERHEAD", "Cabin Overhead Lights");
        AddKnob(v, "C680_CABIN_OVERHEAD_BRT", "SW_SOV_LIGHT_OVERHEAD_BRT", "Cabin Overhead Brightness", max: 1);
        AddSwitch(v, "C680_LIGHT_VANITY", "SW_SOV_LIGHT_VANITY", "Vanity Light");
        AddSwitch(v, "C680_LIGHT_BAG", "SW_SOV_LIGHTS_BAGGAGE", "Baggage Compartment Light");
        // The selector the touchscreen's Audio & Radios CABIN slider and the PAX display write (0-1); SOV_Animations.xml
        // copies it, times 100, into L:PAX_MUSIC_VOL every frame, so a write to that one snapped back (measured 2026-12-06).
        AddKnob(v, "C680_MUSIC_VOL", "PAX_MUSIC_VOL_SEL", "Cabin Music Volume", max: 1);

        foreach (var k in new[] { "C680_THR_L", "C680_THR_R", "C680_FLAP_DEG", "C680_GEAR_C", "C680_GEAR_L", "C680_GEAR_R",
            "C680_PARK_BRAKE_STATE" })
            Cache(v, k);
        // The three legs stay silent one by one: they speak as ONE gear line, as the EIS gear gauge shows them, under
        // the one Ctrl+M row "Gear" ([C680-46]); the lever and the lock L:vars are never what is announced.
        return v;
    }

    private static readonly List<string> ThrustControls = new() { "C680_THR_SET", "C680_THR_L_SET", "C680_THR_R_SET", "C680_REV_L", "C680_REV_R", "C680_AT_LOCK" };
    private static readonly List<string> ThrustDisplay = new() { "C680_THR_L", "C680_THR_R", "C680_REV_L_DOOR", "C680_REV_R_DOOR", "C680_N1_TGT_L", "C680_N1_TGT_R", "C680_AT_STATUS" };
    private static readonly List<string> FlapsControls = new() { "C680_FLAPS", "C680_SPEEDBRAKE", "C680_FLAPS_RESET", "C680_TRIM_NU", "C680_TRIM_ND", "C680_TRIM_AIL_L", "C680_TRIM_AIL_R", "C680_TRIM_RUD_L", "C680_TRIM_RUD_R", "C680_TRIM_PITCH_SET", "C680_TRIM_AIL_SET", "C680_TRIM_RUD_SET", "C680_SEC_TRIM_COVER", "C680_SEC_TRIM" };
    private static readonly List<string> FlapsDisplay = new() { "C680_FLAP_DEG", "C680_SPOILER", ElevatorTrimKey, "C680_TRIM_AIL", "C680_TRIM_RUD" };
    private static readonly List<string> GearControls = new() { "C680_GEAR", "C680_PARK_BRAKE", "C680_EMER_BRAKE", "C680_GRAV_GEAR_MAIN", "C680_GRAV_GEAR_NOSE", "C680_GEAR_BLOWDOWN" };
    private static readonly List<string> GearDisplay = new() { GearStateKey, "C680_GEAR_C", "C680_GEAR_LOCK_C", "C680_GEAR_L", "C680_GEAR_LOCK_L", "C680_GEAR_R", "C680_GEAR_LOCK_R", "C680_GEAR_POWER", "C680_PARK_BRAKE_STATE", "C680_GEAR_SOLENOID", "C680_ANTISKID", "SIM_ON_GROUND" };
    private static readonly List<string> FlightControlsControls = new() { "C680_CONTROL_LOCK", "C680_RUDDER_BIAS_COVER", "C680_RUDDER_BIAS", "C680_CSF_DISC", "C680_TILLER" };
    private static readonly List<string> FlightControlsDisplay = new() { "C680_RB_POWERED", "C680_AIL_DISC", "C680_ELEV_DISC", "C680_SHAKER_L", "C680_SHAKER_R", "C680_OVERSPEED" };
    private static readonly List<string> YokeControls = new() { "C680_IDENT", "C680_MIC_L", "C680_MIC_R", "C680_COM1_121", "C680_COM2_121" };
    private static readonly List<string> YokeDisplay = new() { "C680_WHO_FLIES" };
    private static readonly List<string> SignsControls = new() { "C680_SEAT_BELTS", "C680_PAX_SAFETY", "C680_CABIN_OVERHEAD", "C680_CABIN_OVERHEAD_BRT", "C680_LIGHT_VANITY", "C680_LIGHT_BAG", "C680_MUSIC_VOL" };

    // The panel's writes are built in C680Commands ([C680-1]); the plain switches' are C680Commands.PlainLVarKeys.

    /// <summary>
    /// A typed pitch trim (degrees nose up, as the panel row and the EIS gauge read it), confirmed once (CORE-7), also
    /// with trim announcements off, in the call-out's words: "Pitch trim set to 3.4 nose up, takeoff band". The call-out
    /// is told, so the stabiliser arriving there, and the way there, is not spoken again
    /// (<see cref="BaseAircraftDefinition.NoteElevatorTrimAnnounced"/>).
    /// </summary>
    internal string NoteTypedPitchTrim(double degrees)
    {
        double sent = C680Commands.ClampPitchTrimDegrees(degrees);
        NoteElevatorTrimAnnounced(sent);
        return "Pitch trim set to " + C680Trim.StabilizerWords(sent, OnGround);
    }

    /// <summary>The pitch trim buttons: a press reads the stabiliser back where it stops, never "pressed" ([C680-25]).</summary>
    private static readonly HashSet<string> PitchTrimButtons = new(StringComparer.Ordinal) { "C680_TRIM_NU", "C680_TRIM_ND" };

    /// <summary>After a pitch trim press, how long until the stabiliser is read back: past the press's travel and one batch.</summary>
    private const int PitchTrimReadBackMs = 1500;

    private int _pitchTrimPressSeq;

    /// <summary>
    /// "Trim 3.5 nose up": the stabiliser once a run of presses has stopped (only the last press of a run speaks), in the
    /// call-out's words, and the call-out is told so it does not say the same travel again
    /// (<see cref="BaseAircraftDefinition.NoteElevatorTrimAnnounced"/>). Said also with trim call-outs off: it confirms a
    /// direct press (CORE-7).
    /// </summary>
    private void ReadBackPitchTrim(ScreenReaderAnnouncer announcer)
    {
        int ticket = ++_pitchTrimPressSeq;
        // The call-out stays quiet meanwhile, or it said the first step and the read-back said it again (live 2026-12-09).
        QuietElevatorTrimFor(PitchTrimReadBackMs + 500);
        After(PitchTrimReadBackMs, () =>
        {
            if (ticket != _pitchTrimPressSeq || !Has(ElevatorTrimKey)) return;
            double degrees = Live(ElevatorTrimKey);
            NoteElevatorTrimAnnounced(degrees);
            announcer.Announce(DescribeElevatorTrim(degrees).Phrase);
        });
    }

    /// <summary>The shared stabiliser call-out in the gauge's words ([C680-49]): "Trim 3.4 nose up", "Trim 0.0".</summary>
    protected override (double Key, string Phrase) DescribeElevatorTrim(double degrees)
        => (C680Trim.StabilizerTenths(degrees), "Trim " + C680Trim.StabilizerWords(degrees, OnGround));

    /// <summary>On the ground, from the base class's batched SIM_ON_GROUND; unknown counts as airborne (no band said).</summary>
    private bool OnGround => Live("SIM_ON_GROUND") >= 0.5;

    /// <summary>The three trim rows in the gauge's words, "takeoff band" added on the ground inside it ([C680-49]).
    /// The aileron and rudder settles speak the same text (<see cref="SettledText"/>).</summary>
    private bool TryTrimDisplay(string key, double value, out string displayText)
    {
        displayText = key switch
        {
            ElevatorTrimKey => C680Trim.StabilizerWords(value, OnGround),
            "C680_TRIM_AIL" => C680Trim.WithBand(OwnFormat(GetVariables()[key], value), OnGround && C680Trim.AileronInBand(value)),
            "C680_TRIM_RUD" => C680Trim.WithBand(OwnFormat(GetVariables()[key], value), OnGround && C680Trim.RudderInBand(value)),
            _ => string.Empty
        };
        return displayText.Length > 0;
    }
}
