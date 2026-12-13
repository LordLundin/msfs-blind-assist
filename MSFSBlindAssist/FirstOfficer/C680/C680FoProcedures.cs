namespace MSFSBlindAssist.FirstOfficer.C680;

using MSFSBlindAssist.Aircraft.Citation680;
using E = C680FoStateEvaluator;

/// <summary>
/// The Citation Sovereign+ procedures: one phase per checklist of the aircraft's short normal card, in its order
/// and under its titles, so each flow's read-back is the card's own checklist (<see cref="C680FoReadback"/>).
/// The steps of a phase are the aircraft's full normal checklists for it, spelled out one control at a time, and
/// nothing is hidden inside a step: an engine start, the APU start and the standby power test are their own
/// writes and waits.
///
/// The First Officer is there to take work off the pilot in the busy phases, not to copy a two-crew workflow.
/// It sets the switches, levers it can set to a fixed value (the speedbrakes, the trims after landing) and waits
/// on what it can read; a check it can only read speaks up when it does not hold. The Captain's own steps are
/// spoken and never written, grouped at the top or bottom of a flow: the throttles, the flap settings and the
/// brake handle, the FMS, V speeds and landing elevation (FO-2), external power, the checks done with hands and
/// eyes, and everything the list leaves "as required" or "as desired" ([FOC-4]). The touchscreen items it does own
/// (NAV lights, transponder, radar) it sets without the touchscreen, so the pilot's page never moves
/// (<see cref="SkywardC680Definition.FirstOfficerWriteKeys"/>). A guard comes first even so (FO-25), and a gear line's read-only wait
/// stays last (FO-13).
///
/// A flow runs in any normal condition: a step already done is "Already set", and a source the pilot chose
/// (external power or the APU) is left as it is. It refuses only a real ordering fault, read-only, before it
/// writes anything (FO-25): no start without the batteries, nothing that cuts engines or power in the air, no
/// power-down over a running engine.
/// </summary>
internal static class C680FoProcedures
{
    public const string Preparation = "PREPARATION", ApuStart = "APU_START", BeforeEngineStart = "BEFORE_ENGINE_START",
        AfterStart = "AFTER_START", Taxi = "TAXI", LineUp = "LINE_UP", BeforeTakeoff = "BEFORE_TAKEOFF",
        AfterTakeoff = "AFTER_TAKEOFF", Climb = "CLIMB", Descent = "DESCENT", Approach = "APPROACH",
        BeforeLanding = "BEFORE_LANDING", AfterLanding = "AFTER_LANDING", Parking = "PARKING", Shutdown = "SHUTDOWN";

    /// <summary>Selector positions, as the definition's rows name them.</summary>
    private const int EmerLtsArm = 0, EmerLtsOff = 2, StandbyOn = 0, StandbyOff = 1, StandbyTest = 2, GenOn = 0,
        KnobOff = 0, KnobOn = 1, KnobStart = 2, CrossfeedOff = 1, BleedNorm = 2, GearUp = 0, GearDown = 1,
        FlapsUp = 0, FlapsFull = 3, XpdrStandby = 1, XpdrAltitude = 4;

    /// <summary>The First Officer's avionics settings, as <see cref="C680AvionicsSettings"/> numbers them.</summary>
    private static readonly int TrafficAuto = IndexOf(C680AvionicsSettings.TrafficModes, "Auto"),
        RadarOff = IndexOf(C680AvionicsSettings.RadarModes, "Off"),
        RadarStandby = IndexOf(C680AvionicsSettings.RadarModes, "Standby"),
        RadarWeather = IndexOf(C680AvionicsSettings.RadarModes, "Weather");

    private static int IndexOf(IReadOnlyList<string> list, string item)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == item) return i;
        throw new ArgumentException($"{item} is not one of {string.Join(", ", list)}");
    }

    /// <summary>"ENGINE RUN/STOP Button (N2 ≥ 9%): RUN", the aircraft's Starting Engines list.</summary>
    public const double RunAtN2 = 9;
    /// <summary>How long the starter may take to reach <see cref="RunAtN2"/> before the start is given up.</summary>
    public const int StarterSpinUpSeconds = 40;
    /// <summary>"Abort start if stabilized idle is not achieved within 90 seconds of engine light up", with a
    /// margin for the light-up itself (15 seconds in the same list).</summary>
    public const int IdleSeconds = 105;
    /// <summary>The APU knob rests at On this long before Start: its fire light flashes and its readings appear.</summary>
    public const int ApuOnSettleSeconds = 3;
    /// <summary>How long the APU may take to reach its running RPM.</summary>
    public const int ApuStartSeconds = 90;
    /// <summary>The definition holds STBY PWR in Test for three seconds and lets it spring to Off; this waits past it.</summary>
    public const int StandbyTestSeconds = 6;
    /// <summary>How long the aux hydraulic pump may run for a cold parking brake before the flow switches it off
    /// again: inside the two minutes after which the pump warns (owner, 2026-12-10), with time for the Captain to set
    /// the brake again after <see cref="ParkBrakePromptSeconds"/>. Live 2026-12-10, cold and dark: handle set, PARK
    /// BRAKE LOW PRESS, the handle set again and the pump on, 2700 psi and Held, all in 38 s.</summary>
    public const int AuxPumpBrakeWaitSeconds = 60;

    /// <summary>
    /// When the brake still does not hold on the pump's pressure, the Captain is asked to set it again with the toe brakes
    /// held: the aircraft holds on pressure only when the handle was last set with the toe brakes pressed (measured
    /// 2026-12-13: set without them, 45 s of 2700 psi left it Released). The pressure is up about 2 s after the pump.
    /// </summary>
    public const int ParkBrakePromptSeconds = 10;

    internal const string ParkBrakeNotHoldingPrompt = "Parking brake not holding. Hold the toe brakes and set it again.";
    /// <summary>Shutdown waits this long after the lights before the batteries go off.</summary>
    public const int BatteriesOffDelaySeconds = 30;

    /// <summary>The stabilizer set after landing, ready for the next departure: the takeoff band's middle, in the
    /// whole degrees the pitch trim set takes.</summary>
    public static readonly int StabTakeoffDegrees =
        (int)Math.Round((C680Trim.StabilizerBandMinDeg + C680Trim.StabilizerBandMaxDeg) / 2, MidpointRounding.AwayFromZero);

    private static bool On(double v) => v > 0.5;
    private static Func<double, bool> Is(int n) => v => Math.Abs(v - n) < 0.5;
    private static bool ExtPowerOn(C680FoStateEvaluator s) => s.IsPosition(E.ExternalPowerOffField, 0);

    /// <summary>
    /// Every phase in flying order. <paramref name="manageYawDamper"/> is the "Manage yaw damper" setting, read
    /// when a step runs: off, the yaw damper steps are left to the Captain.
    /// </summary>
    public static List<C680FoPhase> Build(Func<bool> manageYawDamper) => new()
    {
        BuildPreparation(), BuildApuStart(), BuildBeforeEngineStart(), BuildAfterStart(),
        BuildTaxi(manageYawDamper), BuildLineUp(manageYawDamper), BuildBeforeTakeoff(manageYawDamper),
        BuildAfterTakeoff(), BuildClimb(), BuildDescent(), BuildApproach(), BuildBeforeLanding(),
        BuildAfterLanding(manageYawDamper), BuildParking(), BuildShutdown(),
    };

    // A read-back line of this phase, by the aircraft's own words for it.
    private static string L(string phase, string action, int occurrence = 1) => C680FoReadback.LineId(phase, action, occurrence);

    // The yaw damper off for a ground roll: the rudder steers the nosewheel only with it off. Left alone when the
    // setting is off, and while the autopilot is engaged (switching the yaw damper off would take it with it).
    private static C680FoPhase YawDamperOff(this C680FoPhase p, string id, Func<bool> manage)
        => p.Set(id, "Yaw damper: off", "C680_AP_YD", 0, E.YawDamperOffField, On)
            .LeaveAlone(s => !manage() || !s.IsOn(E.AutopilotOffField),
                "Yaw damper left to you.");

    // A guard: read-only, and the flow stops when it does not hold (FO-25).
    private static C680FoPhase Guard(this C680FoPhase p, string id, string label, string field, int seconds = 3)
        => p.Check(id, label, field, On, seconds).StopOnFailure();

    // One engine's start as the aircraft's Starting Engines list has it, one row per action and wait. A start
    // that does not get there stops the flow, and the executor puts it back ([FOC-6]).
    private static C680FoPhase EngineStart(this C680FoPhase p, string prefix, bool left, params string[] cl)
    {
        string side = left ? "Left" : "Right";
        string running = left ? E.LeftRunningField : E.RightRunningField;
        return p
            .Run(prefix + "_STARTER", $"{side} engine: starter", left ? "C680_STARTER_L" : "C680_STARTER_R", 1, running, On).StopOnFailure()
            .Check(prefix + "_N2", FormattableString.Invariant($"{side} engine N2 at {RunAtN2:0} percent"),
                left ? E.LeftN2Field : E.RightN2Field, v => v >= RunAtN2, StarterSpinUpSeconds).StopOnFailure()
            .RunOnlyIfSent(prefix + "_STARTER")
            .Set(prefix + "_RUN", $"{side} RUN/STOP button: run", left ? "C680_RUN_L" : "C680_RUN_R", 1,
                left ? E.LeftRunField : E.RightRunField, On).StopOnFailure()
            .Check(prefix + "_IDLE", $"{side} engine at idle", running, On, IdleSeconds, cl).StopOnFailure();
    }

    /// <summary>Whether the First Officer switches the aux pump on for the parking brake: the brake reads definitively
    /// released (unread is not released, so nothing is switched on blind) and the pump does not read on (a pump the
    /// pilot runs is the pilot's). Pure.</summary>
    internal static bool AuxPumpNeeded(double parkBrakeState, double auxPump)
        => !double.IsNaN(parkBrakeState) && parkBrakeState < 0.5 && !(auxPump > 0.5);

    private const string ParkBrakeStateKey = "C680_PARK_BRAKE_STATE";

    // Cold and dark the brakes have no hydraulic pressure: the handle set gives PARK BRAKE LOW PRESS and the brake
    // stays Released (live 2026-12-10). Only then, and only with the pump off, the First Officer switches the aux
    // pump on, waits for the brake to hold, and switches it off again; the Captain's handle may come before or
    // after the pump (both held live). A brake already holding adds nothing, silently. A stop in between has the
    // executor switch the pump off ([FOC-7]).
    private static C680FoPhase AuxPumpForParkBrake(this C680FoPhase p, string prefix)
        => p.SetWhen(prefix + "_ON", "Aux hydraulic pump: on, for the parking brake", C680FoActionExecutor.AuxPumpKey, 1,
                s => AuxPumpNeeded(s.GetValue(ParkBrakeStateKey), s.GetValue(C680FoActionExecutor.AuxPumpKey)))
            .Check(prefix + "_BRAKE", "Parking brake holding on aux pump pressure", ParkBrakeStateKey, On, AuxPumpBrakeWaitSeconds)
            .CaptainPrompt(ParkBrakePromptSeconds, ParkBrakeNotHoldingPrompt)
            .RunOnlyIfSent(prefix + "_ON")
            .SetWhen(prefix + "_OFF", "Aux hydraulic pump: off", C680FoActionExecutor.AuxPumpKey, 0, _ => true)
            .RunOnlyIfSent(prefix + "_ON");

    private static C680FoPhase BuildPreparation()
    {
        const string P = Preparation;
        return new C680FoPhase(P, "Preparation", "Standby power test, emergency lights, batteries, the gear check and the voice recorder test.")
            .Captain("PR_EFB", "EFB: synced and on.", null, L(P, "EFB"))
            .Captain("PR_PREFLIGHT", "Preflight inspection: done. In the sim, remove the covers on the EFB Home page.", null, L(P, "PREFLIGHT INSPECTION"))
            .Captain("PR_CABIN", "Cabin: check. Circuit breakers: in. Seats and pedals: adjusted.", null,
                L(P, "CABIN"), L(P, "CIRCUIT BREAKERS"), L(P, "SEATS AND PEDALS"))
            .Captain("PR_THROTTLES", "Throttles: cutoff.",
                s => s.IsOn(E.ThrottlesIdleField) && s.IsOn(E.RunBothStopField), L(P, "THROTTLES"))
            .Run("PR_STBY_TEST", "Standby power: test, hold 3 seconds", "C680_STBY_PWR", StandbyTest, "C680_STBY_PWR", Is(StandbyOn))
            .Check("PR_STBY_TESTED", "Standby power test done", "C680_STBY_PWR", Is(StandbyOff), StandbyTestSeconds)
            .RunOnlyIfSent("PR_STBY_TEST")
            .Set("PR_STBY", "Standby power: on", "C680_STBY_PWR", StandbyOn, L(P, "STBY GYRO"))
            .Set("PR_EMER_LTS", "Emergency lights: arm", "C680_EMER_LTS", EmerLtsArm, L(P, "EMER LTS SWITCH"))
            .Multi("PR_BATT", "Both batteries: on", new[] { ("C680_BATT_L", 1), ("C680_BATT_R", 1) }, E.BattsOnField, On, L(P, "BATT BUTTON(BOTH)"))
            .Check("PR_BATT_VOLTS", FormattableString.Invariant($"Battery voltage: {E.MinimumBatteryVolts:0} volts minimum"),E.BatteryVoltsField, On, 10, L(P, "BATT VOLTAGE"))
            .Multi("PR_ELEC", "Both ELEC buttons: norm", new[] { ("C680_ELEC_L", 1), ("C680_ELEC_R", 1) }, E.ElecNormField, On, L(P, "ELEC BUTTON(BOTH)"))
            .Check("PR_GEAR", "Landing gear handle: down, three green", E.GearDownLockedField, On, 5)
            .Run("PR_CVR", "Voice recorder test: press, hold 5 seconds", "C680_CVR_TEST", 1, null, null, L(P, "CVR"))
            .Captain("PR_FLAPS", "Flap handle: agrees with the flap position.", null, L(P, "FLAP HANDLE"))
            // The trims are set in APU Start, after the load they depend on (AP_TRIMS).
            .Captain("PR_WARNING", "Warning systems: check, off. System tests on the MFD touchscreen, Initialization.", null, L(P, "WARNING SYSTEMS"))
            .Captain("PR_POWER", "Power source: as desired. External power, or run APU Start. Warning: never use external power on MSFS 2020. It breaks the whole electrical system.",
                s => s.IsOn(E.PowerSourceField));
    }

    private static C680FoPhase BuildApuStart()
    {
        const string P = ApuStart;
        const string ExtPower = "External power is on line: APU left alone.";
        return new C680FoPhase(P, "APU Start", "The APU started and its generator and bleed on line, avionics and interior power, the cabin signs.")
            .Guard("AP_BATT", "Batteries on", E.BattsOnField)
            .Set("AP_NAV", "NAV lights: on", "C680_FO_NAV_LIGHTS", 1, "C680_NAV_LT", On, L(P, "NAV LIGHTS"))
            .Set("AP_INTERIOR_OFF", "Interior button: off for the battery start", "C680_INTERIOR", 0)
            .LeaveAlone(s => !s.IsPosition(E.PowerSourceField, 0), "A power source is on line: interior left on.")
            .Set("AP_APU_ON", "APU: on", "C680_APU_KNOB", KnobOn, "C680_APU_KNOB", v => v > 0.5)
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Wait("AP_APU_SETTLE", "APU to settle", ApuOnSettleSeconds)
            .RunOnlyIfSent("AP_APU_ON")
            .Run("AP_APU_START", "APU: start", "C680_APU_KNOB", KnobStart, E.ApuRunningField, On, L(P, "APU"))
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Check("AP_APU_RUNNING", "APU running", E.ApuRunningField, On, ApuStartSeconds).StopOnFailure()
            .RunOnlyIfSent("AP_APU_START")
            .Set("AP_GEN", "APU generator: on", "C680_APU_GEN", GenOn, E.ApuGenOnLineField, On, L(P, "APU GEN"))
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Check("AP_GEN_LINE", "APU generator on line", E.ApuGenOnLineField, On, 20)
            .RunOnlyIfSent("AP_GEN")
            .Set("AP_BLEED", "APU bleed: on", "C680_APU_BLEED", 1, L(P, "APU BLEED"))
            .LeaveAlone(ExtPowerOn, ExtPower)
            .Multi("AP_AVN", "Both avionics buttons: on", new[] { ("C680_AVN_L", 1), ("C680_AVN_R", 1) }, E.AvionicsOnField, On, L(P, "AVN BUTTONS"))
            .Set("AP_INTERIOR", "Interior button: norm", "C680_INTERIOR", 1, L(P, "INTERIOR BUTTON"))
            .Multi("AP_SIGNS", "Cabin signs: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On, L(P, "CABIN SIGNS"))
            .Captain("AP_INT_LIGHTS", "Interior lights: as required.", null, L(P, "INTERIOR LIGHTS"))
            .Captain("AP_GALLEY", "Galley preparation: as required.", null, L(P, "GALLEY PREPARATION"))
            .Captain("AP_LOAD", "Payload and fuel: loaded on the EFB.")
            // The card's Preparation lines, set here: the takeoff trim depends on the load just entered.
            .Captain("AP_TRIMS", "Stabilizer, aileron and rudder trim: check, set for takeoff.", null,
                L(Preparation, "STABILIZER TRIM"), L(Preparation, "AILERON/RUDDER TRIM"))
            .Captain("AP_FMS", "FMS: initialized and programmed.", null, L(P, "FMS"))
            .Captain("AP_DEPARTURE", "Departure settings: checked. Takeoff data and V speeds on the MFD touchscreen.", null, L(P, "DEPARTURE SETTINGS"));
    }

    private static C680FoPhase BuildBeforeEngineStart()
    {
        const string P = BeforeEngineStart;
        return new C680FoPhase(P, "Engine Start","Your checks and clearance, then lights and signs, APU air off, and both engines started, left first.")
            .Guard("BS_BATT", "Batteries on", E.BattsOnField)
            .Captain("BS_PARK", "Parking brake: set.", s => s.IsOn("C680_PARK_BRAKE"))
            .Captain("BS_DOOR", "Cabin door: closed, on the EFB.", null, L(P, "CABIN DOOR"))
            .Captain("BS_PAX", "Passenger briefing, seats and seat belts, cockpit windows: done.", null,
                L(P, "PAX BRIEFING"), L(P, "SEATS/SEATBELTS"), L(P, "COCKPIT WINDOWS"))
            .Captain("BS_EICAS", "EICAS, fuel quantity and balance: check.", null, L(P, "EICAS"), L(P, "FUEL QUANTITY AND BALANCE"))
            .Captain("BS_ATIS", "ATIS and FMS: as required.", null, L(P, "ATIS/CLEARANCE/FMS"))
            .Captain("BS_ACARS", "Start ACARS.")
            .Captain("BS_EXT_PWR", "External power: disconnected. Chocks: removed, on the EFB.", s => s.IsOn(E.ExternalPowerOffField))
            .Captain("BS_CLEARANCE", "Obtain pushback and start clearance.")
            .AuxPumpForParkBrake("BS_AUX_HYD")
            .Check("BS_PARK_HOLDING", "Parking brake holding", "C680_PARK_BRAKE_STATE", On, 5, L(P, "PARK BRAKE")).StopOnFailure()
            .Set("BS_RECOG", "Ground recognition light: on", "C680_RECOG", 1)
            .Set("BS_NAV", "NAV lights: on", "C680_FO_NAV_LIGHTS", 1, "C680_NAV_LT", On, L(P, "GND RECOG&NAV LIGHTS"))
            .Set("BS_PAX_SAFETY", "Passenger safety: on", "C680_PAX_SAFETY", 1, L(P, "PAX SAFETY"))
            .Set("BS_MAX_COOL", "APU max cool: off", "C680_MAX_COOL", 0, L(P, "APU MAX COOL"))
            .Set("BS_APU_BLEED", "APU bleed air: off", "C680_APU_BLEED", 0, L(P, "APU BLEED AIR"))
            .EngineStart("BS_L", left: true)
            .EngineStart("BS_R", left: false, L(P, "ENG START BUTTON"));
    }

    private static C680FoPhase BuildAfterStart()
    {
        const string P = AfterStart;
        return new C680FoPhase(P, "After Start", "Generators, the bus tie read, interior power, gust lock, bleed air and crossfeed, then your checks.")
            .Guard("AS_RUNNING", "Both engines running", E.EnginesRunningField)
            .Multi("AS_GEN", "Both generators: on", new[] { ("C680_GEN_L", GenOn), ("C680_GEN_R", GenOn) }, E.GensOnLineField, On, L(P, "DC AMPS AND VOLTS"))
            // Read only: on the ground the aircraft opens the bus tie itself once both generators are on line; its
            // button answers only in the air. A tie still closed is spoken as a skip. Measured on 2020 (2026-12-09):
            // the right generator came on line 13 s after its switch and the tie opened 1 s later, so 30 s.
            .Check("AS_BUS_TIE", "Bus tie: open", E.BusTieOpenField, On, 30, L(P, "BUS TIE BUTTON"))
            .Set("AS_INTERIOR", "Interior button: on", "C680_INTERIOR", 1)
            .Set("AS_CONTROL_LOCK", "Gust lock: released", "C680_CONTROL_LOCK", 0)
            .Multi("AS_BLEED", "Bleed air knobs and pressure source: norm",
                new[] { ("C680_BLEED_L", BleedNorm), ("C680_BLEED_R", BleedNorm), ("C680_PRESS_SRC", BleedNorm) }, E.BleedNormField, On, L(P, "BLEED AIR SYSTEM"))
            .Set("AS_CROSSFEED", "Fuel crossfeed: off", "C680_CROSSFEED", CrossfeedOff)
            .Captain("AS_CONTROLS", "Flight controls: checked.", null, L(P, "FLIGHT CONTROLS"))
            .Captain("AS_AP_TEST", "Autopilot: engage, then disengage with the yoke disconnect.")
            .Captain("AS_FLAPS", "Flaps: set for takeoff.", s => s.IsOn(E.TakeoffFlapsField))
            .Captain("AS_APU", "APU: as required.", null, L(P, "APU"));
    }

    private static C680FoPhase BuildTaxi(Func<bool> manageYd)
    {
        const string P = Taxi;
        return new C680FoPhase(P, "Taxi", "Taxi light and the yaw damper, the configuration and taxi checks read, then your checks.")
            .Set("TX_TAXI_LIGHT", "Taxi light: on", "C680_TAXI", 1, L(P, "TAXI LIGHT"))
            .YawDamperOff("TX_YD", manageYd)
            // Read only, each spoken as a skip when it does not hold.
            .Check("TX_CONFIG", "Flaps and speedbrakes: set for takeoff", E.TakeoffConfigField, On, 3)
            .Check("TX_ANTISKID", "Antiskid: on", "C680_ANTISKID", On, 3)
            .Check("TX_RUDDER_BIAS", "Rudder bias: on", "C680_RB_POWERED", On, 3, L(P, "RUDDER BIAS"))
            .Check("TX_REVERSERS", "Thrust reversers: stowed", E.ReversersStowedField, On, 3, L(P, "THRUST REVERSER"))
            .Captain("TX_XPDR", "Transponder: as required.", null, L(P, "XPNDR"))
            .Captain("TX_ANTI_ICE", "Engine anti-ice: as required.", null, L(P, "ANTI-ICE (ENGINES)"))
            .Captain("TX_PARK", "Parking brake: release when ready to taxi.", s => s.IsPosition("C680_PARK_BRAKE", 0))
            .Captain("TX_BRAKES", "Brakes, nosewheel steering and flight instruments: checked as you start rolling.", null,
                L(P, "BRAKES"), L(P, "NWS"), L(P, "FLIGHT INSTRUMENTS"))
            .Captain("TX_TRIMS_SPEEDS", "Trims and speeds: checked.", null, L(P, "FLAPS/SPEEDBRAKES/TRIMS/SPEEDS"))
            .Captain("TX_CABIN", "Cabin: ready. Crew briefing: completed.", null, L(P, "CABIN"), L(P, "CREW BRIEFING"));
    }

    private static C680FoPhase BuildLineUp(Func<bool> manageYd)
    {
        const string P = LineUp;
        return new C680FoPhase(P, "Line Up", "Anti-collision lights, the seat belt sign recycled, the yaw damper off, speedbrakes and trim read.")
            .Set("LU_ANTI_COLL", "Anti-collision lights: on", "C680_ANTI_COLL", 1, L(P, "ANTI COL"))
            .Sequence("LU_SEAT_BELTS", "Seat belt sign: recycle, on", new[] { ("C680_SEAT_BELTS", 0), ("C680_SEAT_BELTS", 1) }, L(P, "SEAT BELT SIGN"))
            .Run("LU_RADAR", "Radar: WX", C680AvionicsSettings.RadarKey, RadarWeather, null, null, L(P, "RADAR / TERRAIN"))
            // The transponder at Altitude, then the traffic mode to the touchscreen's Auto, which is TA/RA (a
            // transponder mode other than Altitude would put the traffic mode back to Standby). TA/RA is a traffic
            // mode on the G5000, not a transponder mode, so the line names each as the touchscreen does.
            .Sequence("LU_XPDR", "Transponder: ALT, traffic: Auto (TA/RA)",new[] { ("C680_FO_XPDR_MODE", XpdrAltitude), (C680AvionicsSettings.TrafficModeKey, TrafficAuto) }, L(P, "XPNDR"))
            .YawDamperOff("LU_YD", manageYd)
            .Check("LU_SPEEDBRAKE", "Speedbrakes retracted", E.SpeedbrakeRetractedField, On, 3)
            .Check("LU_STAB_TRIM", "Stabilizer trim in the takeoff band", E.StabInBandField, On, 3)
            .Captain("LU_RWY_HDG", "Runway heading: checked.", null, L(P, "RWY HDG"))
            .Captain("LU_FD", "Flight director: HDG, NAV or LNAV.", null, L(P, "FLIGHT DIRECTOR"))
            .Captain("LU_CLEARANCE", "Obtain takeoff clearance.");
    }

    private static C680FoPhase BuildBeforeTakeoff(Func<bool> manageYd)
    {
        const string P = BeforeTakeoff;
        return new C680FoPhase(P, "Before Takeoff", "Cleared for takeoff: pitot heat, landing lights and the gust lock.")
            .Multi("BT_PITOT", "Pitot static: on", new[] { ("C680_PITOT_L", 1), ("C680_PITOT_R", 1) }, E.PitotOnField, On, L(P, "PITOT / STATIC"))
            .Multi("BT_LDG_LIGHTS", "Landing lights: on", new[] { ("C680_LDG_L", 1), ("C680_LDG_R", 1) }, E.LandingLightsOnField, On, L(P, "LANDING LIGHTS"))
            .Set("BT_CONTROL_LOCK", "Gust lock: released", "C680_CONTROL_LOCK", 0, L(P, "GUST LOCK"))
            .YawDamperOff("BT_YD", manageYd)
            .Check("BT_SPEEDBRAKE", "Speedbrakes retracted", E.SpeedbrakeRetractedField, On, 3)
            .Captain("BT_EICAS", "EICAS: checked.", null, L(P, "EICAS"))
            .Captain("BT_TIMER", "Timer: start.", null, L(P, "TIMER"));
    }

    private static C680FoPhase BuildAfterTakeoff()
    {
        const string P = AfterTakeoff;
        return new C680FoPhase(P, "After Takeoff", "Gear up, landing lights off, your items, then the gear confirmed up.")
            .Guard("AT_AIRBORNE", "Airborne", E.AirborneField)
            .Set("AT_GEAR", "Landing gear: up", "C680_GEAR", GearUp)
            .LeaveAlone(s => !s.IsOn(E.AirborneField), "On the ground: landing gear left down.")
            .Multi("AT_LDG_LIGHTS", "Landing lights: off", new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0) }, E.LandingLightsOffField, On, L(P, "LANDING LIGHTS"))
            .Captain("AT_ANTI_ICE", "Anti-ice: as required.", null, L(P, "ANTI-ICE"))
            .Captain("AT_FLAPS", "Flaps: up, at V2 plus 10 and above 400 feet.", s => s.IsPosition("C680_FLAPS", FlapsUp), L(P, "FLAPS"))
            .Captain("AT_POWER", "Climb power: MCT.", null, L(P, "CLIMB POWER"))
            // The gear line's own read-only wait, last (FO-13).
            .Check("AT_GEAR_UP", "Landing gear up", E.GearUpField, On, 20, L(P, "LANDING GEAR"));
    }

    private static C680FoPhase BuildClimb()
    {
        const string P = Climb;
        return new C680FoPhase(P, "Climb", "Passing 10,000 feet: recognition and taxi lights off, the APU off before flight level 300.")
            .Multi("CL_LIGHTS", "Recognition and taxi lights: off", new[] { ("C680_RECOG", 0), ("C680_TAXI", 0) }, E.RecogTaxiOffField, On, L(P, "RECOG / TAXI LIGHTS"))
            .Set("CL_APU", "APU: off", "C680_APU_KNOB", KnobOff)
            .Captain("CL_ALTIMETERS", "Altimeters: set standard, cross-checked.", null, L(P, "ALTIMETERS"))
            .Captain("CL_PRESS", "Pressurization: checked.", null, L(P, "PRESSURIZATION"))
            .Captain("CL_SIGNS", "Cabin signs: as required.", null, L(P, "CABIN SIGNS"));
    }

    private static C680FoPhase BuildDescent()
    {
        const string P = Descent;
        return new C680FoPhase(P, "Descent", "Cabin signs and the recognition and taxi lights on, then your descent preparation.")
            .Multi("DS_SIGNS", "Cabin signs: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On, L(P, "CABIN SIGNS"))
            .Multi("DS_LIGHTS", "Recognition and taxi lights: on", new[] { ("C680_RECOG", 1), ("C680_TAXI", 1) }, E.RecogTaxiOnField, On, L(P, "RECOG / TAXI LIGHTS"))
            .Captain("DS_PRESS", "Pressurization: landing elevation set, on the MFD touchscreen.", null, L(P, "PRESSURIZATION"))
            .Captain("DS_ANTI_ICE", "Anti-ice: as required.", null, L(P, "ANTI-ICE"))
            .Captain("DS_SPEEDS", "Speed bugs and nav aids: set. VREF and VAPP are in the table on the EFB's Descent checklist.", null, L(P, "SPEEDBUGS / NAV AIDS"))
            .Captain("DS_BRIEFING", "Approach briefing: completed. EFB: stowed.", null, L(P, "APPROACH BRIEFING"), L(P, "EFB"))
            .Captain("DS_APU", "APU: start as desired, below flight level 200 and 250 knots.");
    }

    private static C680FoPhase BuildApproach()
    {
        const string P = Approach;
        return new C680FoPhase(P, "Approach", "Crossfeed off, then your approach checks.")
            .Set("AR_CROSSFEED", "Fuel crossfeed: off", "C680_CROSSFEED", CrossfeedOff)
            // The long Approach list's "Minimums: Set" (the short card has no line for it, so no link). Off, the aircraft
            // has no minimums to call: the 2026-12-10 flight had them Off and heard no height call-outs. Done when the
            // PFD minimums read baro or radio.
            .Captain("AR_MINIMUMS", "Minimums: set, baro DA or MDA for the approach, on the PFD touchscreen's Minimums page.",
                s => s.IsOn(E.MinimumsSetField))
            .Captain("AR_ALTIMETERS", "Altimeters: set, cross-checked.", null, L(P, "ALTIMETERS"))
            .Captain("AR_PRESS", "Cabin pressure: checked.", null, L(P, "CABIN PRESSURE"))
            .Captain("AR_CABIN", "Cabin: ready.", null, L(P, "CABIN"));
    }

    private static C680FoPhase BuildBeforeLanding()
    {
        const string P = BeforeLanding;
        return new C680FoPhase(P, "Before Landing", "Gear down, speedbrakes in, landing lights on, your items, then the gear confirmed down and locked.")
            .Set("BL_GEAR", "Landing gear: down", "C680_GEAR", GearDown)
            .Set("BL_SPEEDBRAKE", "Speedbrakes: 0", "C680_SPEEDBRAKE", 0, E.SpeedbrakeRetractedField, On, L(P, "SPEEDBRAKES"))
            // The card has them on when cleared to land; set here, so landing needs no second flow.
            .Multi("BL_LDG_LIGHTS", "Landing lights: on", new[] { ("C680_LDG_L", 1), ("C680_LDG_R", 1) }, E.LandingLightsOnField, On, L(P, "LANDING LIGHTS"))
            .Captain("BL_FLAPS", "Flaps: land.", s => s.IsPosition("C680_FLAPS", FlapsFull), L(P, "FLAPS"))
            .Captain("BL_GA_ALT", "Go-around altitude: set.", null, L(P, "GO-AROUND ALTITUDE"))
            .Captain("BL_EICAS", "EICAS: checked.", null, L(P, "EICAS"))
            .Captain("BL_ANTI_ICE", "Anti-ice: as required.", null, L(P, "ANTI-ICE"))
            // The gear line's own read-only wait, last (FO-13).
            .Check("BL_GEAR_DOWN", "Landing gear down, three green", E.GearDownLockedField, On, 20, L(P, "LANDING GEAR"));
    }

    private static C680FoPhase BuildAfterLanding(Func<bool> manageYd)
    {
        const string P = AfterLanding;
        return new C680FoPhase(P, "After Landing", "Speedbrakes, flaps and trims cleaned up, the yaw damper off for taxi, anti-ice, pitot heat and lights off.")
            .Guard("AL_GROUND", "On the ground", E.OnGroundField)
            .Set("AL_SPEEDBRAKE", "Speedbrakes: 0", "C680_SPEEDBRAKE", 0, E.SpeedbrakeRetractedField, On, L(P, "SPEEDBRAKES"))
            .Set("AL_FLAPS", "Flaps: up", "C680_FLAPS", FlapsUp, L(P, "FLAPS"))
            .Multi("AL_AIL_RUD_TRIM", "Aileron and rudder trim: zero", new[] { ("C680_TRIM_AIL_SET", 0), ("C680_TRIM_RUD_SET", 0) }, E.TrimsZeroField, On)
            .Set("AL_STAB_TRIM", "Stabilizer trim: takeoff band", E.PitchTrimSetKey, StabTakeoffDegrees, E.StabInBandField, On, L(P, "TRIMS"))
            .YawDamperOff("AL_YD", manageYd)
            .Multi("AL_WING_AI", "Wing anti-ice: off", new[] { ("C680_AI_WING_L", 0), ("C680_AI_WING_R", 0) }, E.WingAntiIceOffField, On, L(P, "ANTI-ICE"))
            .Multi("AL_PITOT", "Pitot static: off", new[] { ("C680_PITOT_L", 0), ("C680_PITOT_R", 0) }, E.PitotOffField, On, L(P, "PITOT / STATIC"))
            .Multi("AL_LIGHTS", "Landing and recognition lights: off",
                new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0), ("C680_RECOG", 0) }, E.LandingLightsOffField, On, L(P, "LANDING / RECOG LIGHTS"))
            .Set("AL_ANTI_COLL", "Anti-collision lights: off", "C680_ANTI_COLL", 0, L(P, "ANTI COLL LIGHTS"))
            .Run("AL_RADAR", "Radar: standby", C680AvionicsSettings.RadarKey, RadarStandby, null, null, L(P, "RADAR"))
            .Captain("AL_XPDR", "Transponder: as required.", null, L(P, "XPNDR"))
            .Captain("AL_APU", "APU: as required.", null, L(P, "APU"));
    }

    private static C680FoPhase BuildParking()
    {
        const string P = Parking;
        return new C680FoPhase(P, "Parking", "Brake holding, taxi light and anti-ice off, both engines stopped after two minutes at idle, lights and signs off.")
            .Guard("PK_GROUND", "On the ground", E.OnGroundField)
            .Captain("PK_THROTTLES", "Throttles: idle. Parking brake: set.", s => s.IsOn(E.ThrottlesIdleField) && s.IsOn("C680_PARK_BRAKE"))
            .Check("PK_PARK_HOLDING", "Parking brake holding", "C680_PARK_BRAKE_STATE", On, 5, L(P, "PARKING BRAKE")).StopOnFailure()
            .Set("PK_TAXI_LIGHT", "Taxi light: off", "C680_TAXI", 0, L(P, "TAXI LIGHT"))
            .Multi("PK_ANTI_ICE", "All anti-ice: off",
                new[] { ("C680_PITOT_L", 0), ("C680_PITOT_R", 0), ("C680_AI_WING_L", 0), ("C680_AI_WING_R", 0), ("C680_AI_ENG_L", 0), ("C680_AI_ENG_R", 0) },
                E.AntiIceOffField, On)
            // "Operate at idle for two minutes prior to shutdown": counted from when both engines reached idle.
            .Check("PK_COOLED", "Engines two minutes at idle", E.IdleCooledField, On, C680IdleTimer.CoolSeconds + 10).StopOnFailure()
            .Multi("PK_RUN_STOP", "Power levers: cutoff, both RUN/STOP buttons", new[] { ("C680_RUN_L", 0), ("C680_RUN_R", 0) }, E.RunBothStopField, On, L(P, "POWER LEVERS"))
            .LeaveAlone(s => !s.IsOn(E.OnGroundField), "Not on the ground: engines left running.")
            .Set("PK_RECOG", "Ground recognition light: off", "C680_RECOG", 0, L(P, "GND RECOG"))
            .Multi("PK_SIGNS", "Cabin signs: off", new[] { ("C680_SEAT_BELTS", 0), ("C680_PAX_SAFETY", 0) }, E.SignsOffField, On, L(P, "CABIN SIGNS"))
            .Sequence("PK_XPDR", "Transponder: 0000, standby", new[] { ("C680_XPDR_SET", 0), ("C680_FO_XPDR_MODE", XpdrStandby) }, L(P, "TRANSPONDER"))
            .Captain("PK_CHOCKS", "Chocks: in place on the EFB, then release the parking brake.", null, L(P, "CHOCKS"), L(P, "PARKING BRAKE", 2));
    }

    private static C680FoPhase BuildShutdown()
    {
        const string P = Shutdown;
        return new C680FoPhase(P, "Shutdown", FormattableString.Invariant($"Avionics, interior and standby power, the APU and the lights off, then the batteries {BatteriesOffDelaySeconds} seconds later."))
            .Guard("SD_GROUND", "On the ground", E.OnGroundField)
            .Guard("SD_STOPPED", "Engines stopped", E.EnginesStoppedField, 120)
            .Multi("SD_AVN", "Avionics buttons: off", new[] { ("C680_AVN_L", 0), ("C680_AVN_R", 0) }, E.AvionicsOffField, On, L(P, "AVIONICS BUTTONS"))
            .Set("SD_INTERIOR", "Interior button: off", "C680_INTERIOR", 0, L(P, "INTERIOR BUTTON"))
            .Set("SD_EMER_LTS", "Emergency lights: off", "C680_EMER_LTS", EmerLtsOff, L(P, "EMER LTS"))
            .Set("SD_STBY", "Standby power: off", "C680_STBY_PWR", StandbyOff, L(P, "STBY POWER SWITCH"))
            .Run("SD_RADAR", "Radar: off", C680AvionicsSettings.RadarKey, RadarOff, null, null, L(P, "RADAR"))
            .Set("SD_APU", "APU: off", "C680_APU_KNOB", KnobOff, L(P, "APU"))
            .Set("SD_NAV", "NAV lights: off", "C680_FO_NAV_LIGHTS", 0, "C680_NAV_LT", v => v < 0.5, L(P, "NAV LIGHTS"))
            .Multi("SD_LIGHTS", "Exterior lights: off",
                new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0), ("C680_TAXI", 0), ("C680_RECOG", 0), ("C680_PULSE", 0), ("C680_ANTI_COLL", 0), ("C680_WING_LT", 0), ("C680_TAIL_FLOOD", 0) },
                E.ExteriorLightsOffField, On)
            .Wait("SD_WAIT", "Before the batteries go off", BatteriesOffDelaySeconds)
            .Multi("SD_BATT", "Batteries 1 and 2: off", new[] { ("C680_BATT_L", 0), ("C680_BATT_R", 0) }, E.BattsOffField, On, L(P, "BAT 1+2"))
            .LeaveAlone(s => !s.IsOn(E.ParkedField), "Not parked with the engines stopped: batteries left on.");
    }
}
