using System.Globalization;

namespace MSFSBlindAssist.Aircraft.Citation680;

/// <summary>What to do after a closed-loop STBY PWR write has settled.</summary>
public enum C680StandbyStep { Done, Resend, GiveUp }

/// <summary>
/// MSFS 2020 STBY PWR On and Off, closed-loop. Asobo's 3-position template keeps its own idea of the
/// position and writes it back: after a held TEST, the next ON was undone in 3 of 5 tries (measured
/// 2026-12-05 with a 20 ms trace: battery 3 toggled on, the position var stayed OFF, then the template
/// toggled the battery back off); a second ON then stuck. So the definition sends, waits
/// <see cref="SettleMs"/>, reads the position var and battery 3 back, and resends up to
/// <see cref="MaxSends"/> writes in all. Pure, so the decision is pinned by tests.
/// </summary>
public static class C680StandbyPower
{
    public const int SettleMs = 1000;
    public const int MaxSends = 4;

    /// <summary>ON (0) has the switch at 0 and battery 3 closed; OFF (1) the switch at 1 and battery 3 open.</summary>
    public static bool Took(int position, double? switchState, double? battery3)
        => position is 0 or 1 && switchState is { } s && Math.Round(s) == position
           && battery3 is { } b && (b > 0.5) == (position == 0);

    public static C680StandbyStep After(int position, double? switchState, double? battery3, int sends)
        => Took(position, switchState, battery3) ? C680StandbyStep.Done
           : sends >= MaxSends ? C680StandbyStep.GiveUp : C680StandbyStep.Resend;
}

/// <summary>What a PARK BRAKE Set from MSFSBA came to, read back after the brakes were let go.</summary>
public enum C680ParkBrakeOutcome { Held, NoPressure, NotHeld, Unread }

/// <summary>
/// PARK BRAKE Set, as the vendor's brake system needs it ([C680-23]). The handle (<c>L:SW_SOV_PARKING_BRAKE</c>)
/// alone holds nothing: in the plugin's realistic mode (<c>L:SW_SOV_REALISTIC_PB</c> = 1, the EFB option, default on)
/// the brakes latch only while both toe-brake pressures are over 2000 psi with the handle on, toe psi being pedal
/// input x (system pressure / 3000) x system pressure; in simplified mode the handle latches by itself above 2400 psi.
/// So, as the BlueBird 757 sets its realistic brake, MSFSBA sends full braking with the handle in one string, holds
/// it <see cref="HoldMs"/>, lets the pedals go, and reads back <c>BRAKE PARKING POSITION</c>, which the plugin sets
/// exactly when the brakes are applied (handle latched, or chocks). Pure, so the decision and its words are pinned.
/// </summary>
public static class C680ParkingBrake
{
    /// <summary>Full braking held this long with the handle set; the plugin checks every frame.</summary>
    public const int HoldMs = 1500;

    /// <summary>
    /// The least system pressure that can latch: full pedal gives toe psi = p x p / 3000, over 2000 from 2450 psi
    /// (simplified mode needs 2400). Engine pumps give 3000, the AUX pump 2700; the APU drives no pump.
    /// </summary>
    public const double MinHoldPressurePsi = 2450;

    /// <summary>Below this the system is taken as unpressurised ("no hydraulic pressure").</summary>
    public const double NoPressurePsi = 100;

    public static C680ParkBrakeOutcome Decide(double? brakesHeld, double? pressurePsi)
        => brakesHeld is not { } held ? C680ParkBrakeOutcome.Unread
           : held > 0.5 ? C680ParkBrakeOutcome.Held
           : pressurePsi is { } p && p < MinHoldPressurePsi ? C680ParkBrakeOutcome.NoPressure
           : C680ParkBrakeOutcome.NotHeld;

    /// <summary>
    /// What the pilot hears once: the screen reader has already read the pick ("Set"), so only what it cannot say
    /// (CORE-7). Null when the brakes could not be read.
    /// </summary>
    public static string? Message(C680ParkBrakeOutcome outcome, double? pressurePsi) => outcome switch
    {
        C680ParkBrakeOutcome.Held => "Parking brake held",
        C680ParkBrakeOutcome.NoPressure => "Parking brake not held: "
            + (pressurePsi is { } p && p >= NoPressurePsi
                ? string.Create(CultureInfo.InvariantCulture, $"hydraulic pressure only {p:0} psi")
                : "no hydraulic pressure")
            + ". Start an engine or turn on the AUX hydraulic pump.",
        C680ParkBrakeOutcome.NotHeld => "Parking brake not held",
        _ => null
    };
}

/// <summary>One calculator write. <paramref name="Unique"/> = send through ExecuteCalculatorCodeUnique (a valueless repeat would be dropped).</summary>
public readonly record struct C680Command(string Code, bool Unique);

/// <summary>
/// The calculator strings a C680 control runs, built from the cockpit's own click code (model
/// XML) and verified live on the Sovereign+ (2026-09-27). Pure, so every write is pinned by a test;
/// the definition only executes what this returns. An unknown key returns an empty list and the
/// definition's older handlers take it.
///
/// Per simulator: on MSFS 2020 a <c>B:</c> input event sent from MobiFlight's calculator does nothing
/// (each tried once, 2026-12-05, package 1.0.7: STBY PWR, starters, RUN/STOP, GEN, APU GEN, STARTER
/// DISENG), because input events act only inside the model's own behaviour context. There
/// <see cref="Fs2020"/> sends what each input event's own code runs (its K: events and L:vars), measured
/// to act; MSFS 2024 keeps the <c>B:</c> forms measured there.
/// </summary>
public static class C680Commands
{
    /// <summary>
    /// The reverse detents as THROTTLEn_SET positions. The plugin's lever range runs -30 % (full
    /// reverse) to +100 %; a negative THROTTLEn_SET deploys the nozzle (measured: -2000 gave a -20 %
    /// lever and a deploying nozzle). THROTTLEn_DECR is FORWARD thrust — it moved the lever to +22 %.
    /// </summary>
    public const int IdleReverseSet = -1638;   // -10 %
    public const int MaxReverseSet = -4915;    // -30 %, the lever's lower limit

    public static IReadOnlyList<C680Command> For(string key, double value, C680Sim sim)
    {
        // The 2020-only controls (C680ElectricalSources.Switches) exist for 2020 alone.
        if ((sim == C680Sim.Fs2020 || key.EndsWith(C680ElectricalSources.Fs2020Suffix, StringComparison.Ordinal))
            && Fs2020(key, value) is { } fs2020)
            return fs2020;
        switch (key)
        {
            // A repeat of the same pick is byte-identical text, and RUN/STOP can be moved in the cockpit between two picks.
            case "C680_RUN_L": return One(RunStop(1, value > 0.5), unique: true);
            case "C680_RUN_R": return One(RunStop(2, value > 0.5), unique: true);
            // Valueless: a second press in a row would be dropped without the unique path (VAR-4).
            case "C680_STARTER_L": return One("(>B:ENGINE_Starter_1_On)", unique: true);
            case "C680_STARTER_R": return One("(>B:ENGINE_Starter_2_On)", unique: true);
            case "C680_REV_L": return One($"{ReverseSet(value)} (>K:THROTTLE1_SET)");
            case "C680_REV_R": return One($"{ReverseSet(value)} (>K:THROTTLE2_SET)");
            case "C680_THR_L_SET": return One($"{LeverSet(value)} (>K:THROTTLE1_SET)");
            case "C680_THR_R_SET": return One($"{LeverSet(value)} (>K:THROTTLE2_SET)");
            // STBY PWR: 0 ON / 1 OFF / 2 TEST (momentary — the definition holds TEST by repeating this write).
            case "C680_STBY_PWR": return One($"{Position(value)} (>B:ELECTRICAL_Battery_STBY_3_Set)", unique: true);
            // GEN: 0 ON / 1 OFF / 2 RESET. The plugin's ALTERNATOR_SET intercept works but leaves this switch unsynced.
            case "C680_GEN_L": return One($"(>B:ELECTRICAL_Alternator_1_{GenWord(value)})", unique: true);
            case "C680_GEN_R": return One($"(>B:ELECTRICAL_Alternator_2_{GenWord(value)})", unique: true);
            case "C680_APU_GEN": return One($"{Position(value)} (>B:ELECTRICAL_APU_Generator_1_Set)", unique: true);
            case "C680_CABIN_INTERNET":
                return One($"(A:CIRCUIT SWITCH ON:'{CabinInternetCircuit}'_n, Bool) {(value > 0.5 ? 0 : 1)} == if{{ '{CabinInternetCircuit}'_n (>K:ELECTRICAL_CIRCUIT_TOGGLE) }}");
            // The MFD touchscreens' knob drives both of them (the model's LVAR_NAME and LVAR_2_NAME).
            case "C680_KNOB_GTC_MFD":
                string bl = Math.Clamp(value, 0, 100).ToString("0.###", CultureInfo.InvariantCulture);
                return One($"{bl} (>L:WTG3000_Gtc_Backlight:2) {bl} (>L:WTG3000_Gtc_Backlight:3)");
            // PASS OXY knob: the model's SET_STATE also drives the flow (0/0, 1/0, 0/1).
            case "C680_PASS_OXY":
                int oxy = Position(value);
                return One($"{oxy} (>L:Mask_Selector_Position) {(oxy == 1 ? 1 : 0)} (>L:Oxy_Flow) {(oxy == 2 ? 1 : 0)} (>L:Oxy_Flow_Force)");
            // DUMP is guarded: the push acts only with its cover open.
            case "C680_PRESS_DUMP_COVER": return One($"{OnOff(value)} (>B:PRESSURIZATION_Dump_Cover_Set)");
            case "C680_PRESS_DUMP": return One($"(B:PRESSURIZATION_Dump_Cover) if{{ {OnOff(value)} (>B:PRESSURIZATION_Dump_Set) }}");
            // The hydraulic switches act only with their covers open (LEFT_SINGLE_CODE).
            case "C680_HYD_SW_1": return One($"(L:HYDRAULICS_Switch_1_Cover) 1 == if{{ {OnOff(value)} (>L:SW_SOV_HYDRAULICS_Switch_1) }}");
            case "C680_HYD_SW_2": return One($"(L:HYDRAULICS_Switch_2_Cover) 1 == if{{ {OnOff(value)} (>L:SW_SOV_HYDRAULICS_Switch_2) }}");
            // Course knobs (WT_G3000_Knob_Course_Template): one detent per press, push = sync.
            case "C680_CRS1_INC": return One("(>H:AS3000_PFD_1_CRS_INC)", unique: true);
            case "C680_CRS1_DEC": return One("(>H:AS3000_PFD_1_CRS_DEC)", unique: true);
            case "C680_CRS1_SYNC": return One("(>H:AS3000_PFD_1_CRS_PUSH)", unique: true);
            case "C680_CRS2_INC": return One("(>H:AS3000_PFD_2_CRS_INC)", unique: true);
            case "C680_CRS2_DEC": return One("(>H:AS3000_PFD_2_CRS_DEC)", unique: true);
            case "C680_CRS2_SYNC": return One("(>H:AS3000_PFD_2_CRS_PUSH)", unique: true);
            // Fire buttons: the engine ones latch, the rest are held pushes; every covered one needs its cover open.
            case "C680_FIRE_L": return One(Covered("SAFETY_Push_Extinguisher_1", OnOff(value)));
            case "C680_FIRE_R": return One(Covered("SAFETY_Push_Extinguisher_2", OnOff(value)));
            case "C680_FIRE_APU": return One(Covered("SAFETY_Push_Extinguisher_APU", 1), unique: true);
            case "C680_BAG_FIRE": return One(Covered("SAFETY_Push_Baggage_Fire", 1), unique: true);
            case "C680_BAG_BOTTLE": return One(Covered("SAFETY_Push_Sec_Bag_Bottle", 1), unique: true);
            case "C680_BOTTLE_L": return One("1 (>L:SAFETY_Push_Extinguisher_Arm_1)", unique: true);
            case "C680_BOTTLE_R": return One("1 (>L:SAFETY_Push_Extinguisher_Arm_2)", unique: true);
            // Standby instrument (GH3900): the baro knob turns the baro, or moves the menu selection while the menu is open.
            case "C680_SAI_BARO_SET":
                return One($"3 {Math.Round(Math.Clamp(value, 850, 1100) * 16).ToString("0", CultureInfo.InvariantCulture)} (>K:2:KOHLSMAN_SET)");
            case "C680_SAI_KNOB_INC": return One("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ 3 (>K:KOHLSMAN_INC) } els{ 1 (>L:LW_SAI_MOD_SELECTION) }", unique: true);
            case "C680_SAI_KNOB_DEC": return One("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ 3 (>K:KOHLSMAN_DEC) } els{ -1 (>L:LW_SAI_MOD_SELECTION) }", unique: true);
            case "C680_SAI_KNOB_PUSH":
                return One("(L:LW_SAI_MOD_MENU_OPEN, Bool) 0 == if{ (A:KOHLSMAN SETTING STD:3, Bool) ! (>A:KOHLSMAN SETTING STD:3, Bool) } els{ (L:LW_SAI_MOD_MENU_INDEX, number) 0 == if{ 1 (>L:LW_SAI_MOD_SELECTION_CONFIRM, Bool) } }", unique: true);
            // Gear handle: the model lifts it only while the anti-retraction solenoid is energised.
            case "C680_GEAR":
                return One(value > 0.5 ? "1 (>L:SW_SOV_LANDING_GEAR_LEVER, Bool)"
                                        : "(L:SW_SOV_SOLENOID_ENERGIZED, Bool) 1 == if{ 0 (>L:SW_SOV_LANDING_GEAR_LEVER, Bool) }");
            // COM 121.5 pushes: the model's own code (swap to 121.5 and back to the frequency it saved).
            case "C680_COM1_121": return One(Com121(1, "COM_RADIO_SET_HZ"), unique: true);
            case "C680_COM2_121": return One(Com121(2, "COM2_RADIO_SET_HZ"), unique: true);
            case "C680_RUDDER_BIAS": return One($"(L:HANDLING_Push_RudderBias_Cover) 1 == if{{ {OnOff(value)} (>L:HANDLING_Push_RudderBias) }}");
            // Pitch trim: the plugin re-issues a NON-ZERO ELEVATOR_TRIM_SET clamped to the trim stops
            // (1.2 nose down to 6.9 nose up = -17.4 % to 100 %); a zero is dropped, so 0 % is sent as 1.
            case "C680_TRIM_PITCH_SET":
                double units = Math.Round(Math.Clamp(value, MinPitchTrimPercent, 100) * 163.84);
                return One($"{(units == 0 ? 1 : units).ToString("0", CultureInfo.InvariantCulture)} (>K:ELEVATOR_TRIM_SET)");
            // Rudder and aileron trim sets take percent directly (-10 gave -10 %).
            case "C680_TRIM_RUD_SET": return One($"{Pct(value)} (>K:RUDDER_TRIM_SET)");
            case "C680_TRIM_AIL_SET": return One($"{Pct(value)} (>K:AILERON_TRIM_SET)");
            // PARK BRAKE (both simulators: the click writes only this L:var, and the plugin turns the stock
            // PARKING_BRAKE events into it). Set comes with full braking on the axes the plugin intercepts as the
            // pedals ([C680-23], C680ParkingBrake); the definition lets them go with ParkBrakePedalsRelease. Never
            // K:BRAKES: the plugin ramps that like a held key and zeroes the input 350 ms after the last one.
            case "C680_PARK_BRAKE":
                return One(value > 0.5
                    ? "16383 (>K:AXIS_LEFT_BRAKE_SET) 16383 (>K:AXIS_RIGHT_BRAKE_SET) 1 (>L:SW_SOV_PARKING_BRAKE, Bool)"
                    : "0 (>L:SW_SOV_PARKING_BRAKE, Bool)", unique: true);
            case "C680_STARTER_DISENG":
                return new[]
                {
                    new C680Command("(>B:ENGINE_Starter_Disengage_Push)", true),
                    new C680Command("1 (>L:SW_SOV_STARTER_DISENGAGE, bool)", true)
                };
        }
        return Array.Empty<C680Command>();
    }

    /// <summary>
    /// The MSFS 2020 commands, each the code its input event runs (C680-FINDINGS sim2020-commands, 2026-12-05);
    /// null for a key whose 2024 form serves both. Every one is unique: a valueless one would be dropped on a
    /// repeat (VAR-4), STBY PWR TEST is held by repeating it, and each of the others can be moved in the cockpit
    /// between two identical picks.
    /// </summary>
    private static IReadOnlyList<C680Command>? Fs2020(string key, double value)
    {
        switch (key)
        {
            // Asobo's ASOBO_ELECTRICAL_Switch_Battery_STBY_Template (ID 3): battery 3 follows ON, OFF and TEST
            // through the plugin's passed-through TOGGLE_MASTER_BATTERY, and the position var is what the row reads.
            case "C680_STBY_PWR": return One(StandbyFs2020(Position(value)), unique: true);
            // The generator switches' own SET_STATE (0 ON / 1 OFF / 2 RESET). RESET sends OFF's code, as the
            // cockpit does; the plugin models no reset. SET, never the cockpit's OFF TOGGLE: a toggle sent while
            // already off would turn it on.
            case "C680_GEN_L": return One(AlternatorFs2020(1, Position(value) == 0), unique: true);
            case "C680_GEN_R": return One(AlternatorFs2020(2, Position(value) == 0), unique: true);
            case "C680_APU_GEN": return One(ApuGeneratorFs2020(Position(value) == 0), unique: true);
            // The 2020-only controls show the line (1 on line): a pick switches the generator on or off.
            case "C680_GEN_L_FS2020": return One(AlternatorFs2020(1, value > 0.5), unique: true);
            case "C680_GEN_R_FS2020": return One(AlternatorFs2020(2, value > 0.5), unique: true);
            case "C680_APU_GEN_FS2020": return One(ApuGeneratorFs2020(value > 0.5), unique: true);
            // ENGINE_Starter_n's ON_STATE_CHANGED: toggle only while the starter is off.
            case "C680_STARTER_L": return One(StarterOnFs2020(1), unique: true);
            case "C680_STARTER_R": return One(StarterOnFs2020(2), unique: true);
            // The IGNITION_SET template's SET_STATE_ON/OFF; the plugin turns the ignition set into its run input.
            // SET-style events are absolute, so nothing gates them; Run keeps the mixture part (a Stop leaves it at 0).
            case "C680_RUN_L": case "C680_RUN_L_FS2020": return One(RunStopFs2020(1, value > 0.5), unique: true);
            case "C680_RUN_R": case "C680_RUN_R_FS2020": return One(RunStopFs2020(2, value > 0.5), unique: true);
            // The TWO_ENGINES DISENGAGE_STARTER code, then the click's own L:var.
            case "C680_STARTER_DISENG":
                return One("(A:GENERAL ENG STARTER:1, Bool) if{ (>K:TOGGLE_STARTER1) } (A:GENERAL ENG STARTER:2, Bool) if{ (>K:TOGGLE_STARTER2) } " +
                           "1 (>L:SW_SOV_STARTER_DISENGAGE, bool)", unique: true);
        }
        return null;
    }

    private static string StandbyFs2020(int position) => position switch
    {
        0 => "(A:ELECTRICAL MASTER BATTERY:3, bool) ! if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 0 (>L:XMLVAR_STBYBattery_Test) 0 (>L:XMLVAR_BatterySTBY_SwitchState)",
        1 => "(A:ELECTRICAL MASTER BATTERY:3, bool) if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 0 (>L:XMLVAR_STBYBattery_Test) 1 (>L:XMLVAR_BatterySTBY_SwitchState)",
        _ => "(A:ELECTRICAL MASTER BATTERY:3, bool) if{ 3 (>K:TOGGLE_MASTER_BATTERY) } 1 (>L:XMLVAR_STBYBattery_Test) 2 (>L:XMLVAR_BatterySTBY_SwitchState)"
    };

    private static string AlternatorFs2020(int n, bool on) => $"{n} {(on ? 1 : 0)} (>K:2:ALTERNATOR_SET)";
    private static string ApuGeneratorFs2020(bool on) => $"3 {(on ? 1 : 0)} (>K:2:APU_GENERATOR_SWITCH_SET)";
    private static string StarterOnFs2020(int n) => $"(A:GENERAL ENG STARTER:{n}, Bool) ! if{{ (>K:TOGGLE_STARTER{n}) }}";
    private static string RunStopFs2020(int n, bool run)
        => run ? $"16384 (>K:MIXTURE{n}_SET) 1 (>K:TURBINE_IGNITION_SWITCH_SET{n})"
               : $"0 (>K:MIXTURE{n}_SET) 0 (>K:TURBINE_IGNITION_SWITCH_SET{n})";

    /// <summary>The release of a held push (ASOBO_GT_Push_Button_Held), sent after the press; null for a control that latches.</summary>
    public static string? ReleaseOf(string key) => key switch
    {
        "C680_FIRE_APU" => "0 (>L:SAFETY_Push_Extinguisher_APU)",
        "C680_BAG_FIRE" => "0 (>L:SAFETY_Push_Baggage_Fire)",
        "C680_BAG_BOTTLE" => "0 (>L:SAFETY_Push_Sec_Bag_Bottle)",
        "C680_BOTTLE_L" => "0 (>L:SAFETY_Push_Extinguisher_Arm_1)",
        "C680_BOTTLE_R" => "0 (>L:SAFETY_Push_Extinguisher_Arm_2)",
        _ => null
    };

    /// <summary>The pedals let go after a PARK BRAKE Set's hold (no pedal hardware would otherwise keep braking).</summary>
    public static readonly C680Command ParkBrakePedalsRelease =
        new("-16383 (>K:AXIS_LEFT_BRAKE_SET) -16383 (>K:AXIS_RIGHT_BRAKE_SET)", true);

    private static string Covered(string lvar, int value) => $"(L:{lvar}_Cover) 1 == if{{ {value} (>L:{lvar}) }}";

    public const double MinPitchTrimPercent = -17.4;

    /// <summary>
    /// What the pilot hears when the gear handle stays down: the model refuses the lift without the
    /// anti-retraction solenoid (weight on wheels). Null when the lift is allowed or not yet known.
    /// </summary>
    public static string? GearRefusal(double requested, double? solenoid)
        => requested < 0.5 && solenoid is < 0.5
            ? "Gear handle stays down. The anti-retraction solenoid is not energised."
            : null;

    private static string Com121(int n, string setEvent)
        => $"(A:COM ACTIVE FREQUENCY:{n}, Hz) 121500000 != if{{ (A:COM ACTIVE FREQUENCY:{n}, Hz) (>L:SW_SOV_COM_{n}_Prev, HZ) 121500000 (>K:{setEvent}) }} " +
           $"els{{ (L:SW_SOV_COM_{n}_Prev, HZ) 0 == if{{ 124850000 (>K:{setEvent}) }} els{{ (L:SW_SOV_COM_{n}_Prev, HZ) (>K:{setEvent}) }} }}";

    private static string Pct(double v) => Math.Round(Math.Clamp(v, -100, 100), 1).ToString("0.#", CultureInfo.InvariantCulture);

    public const string CabinInternetCircuit = "ATG_4000_BROADBAND_UT580";

    /// <summary>The ON/OFF/RESET switches whose RESET is spring-loaded back to OFF.</summary>
    public static bool SpringsFromResetToOff(string key)
        => key is "C680_GEN_L" or "C680_GEN_R" or "C680_APU_GEN";

    private static int OnOff(double v) => v > 0.5 ? 1 : 0;
    private static int Position(double v) => Math.Clamp((int)Math.Round(v), 0, 2);
    private static string GenWord(double v) => Position(v) switch { 0 => "On", 1 => "Off", _ => "Reset" };

    /// <summary>
    /// The reverser combo's position from the signed lever (GENERAL ENG THROTTLE LEVER POSITION,
    /// percent): at or above -5 % the reverser is stowed, down to -20 % it is at idle reverse,
    /// below that at maximum reverse.
    /// </summary>
    public static double ReverserKey(double leverPercent)
        => leverPercent > -5 ? 0 : leverPercent > -20 ? 1 : 2;

    /// <summary>
    /// MSFS 2024: RUN/STOP state is the mixture lever (0 Stop / 100 Run), the model's own RunStop state.
    /// GENERAL ENG FUEL VALVE reads 1 at rest, so gating on it made the Run press a no-op. MSFS 2020
    /// never gates (<see cref="RunStopFs2020"/>): there the mixture stays 100 at Stop.
    /// </summary>
    private static string RunStop(int engine, bool run)
        => $"(A:GENERAL ENG MIXTURE LEVER POSITION:{engine}, percent) 50 {(run ? "<" : ">=")} if{{ (>B:FUEL_RunStop_{engine}_Toggle) }}";

    private static int ReverseSet(double detent) => (int)Math.Round(detent) switch
    {
        <= 0 => 0,
        1 => IdleReverseSet,
        _ => MaxReverseSet
    };

    private static string LeverSet(double percent)
        => Math.Round(Math.Clamp(percent, 0, 100) * 163.84).ToString("0", CultureInfo.InvariantCulture);

    private static IReadOnlyList<C680Command> One(string code, bool unique = false) => new[] { new C680Command(code, unique) };
}
