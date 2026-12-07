namespace MSFSBlindAssist.FirstOfficer.C680;

using E = C680FoStateEvaluator;
using X = C680FoActionExecutor;

/// <summary>
/// The Citation Sovereign+ procedures: one phase per checklist of the aircraft's short normal card, in its order
/// and under its titles, so each flow's read-back is the card's own checklist (<see cref="C680FoReadback"/>).
/// The steps of a phase are the aircraft's full normal checklists for it, spelled out one control at a time.
///
/// Who does what: the First Officer sets the switches and waits on what it can read. The Captain's own steps
/// are spoken in their place in the order and never written: the throttles and levers, the touchscreens (NAV
/// lights, transponder, radar, the FMS and V speeds, FO-2), external power, the takeoff flap setting, the brake
/// release, the checks done with hands and eyes, and everything the list leaves "as required" or "as desired"
/// (the APU after start among them).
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
    private const int EmerLtsArm = 0, EmerLtsOff = 2, StandbyOn = 0, StandbyOff = 1, GenOn = 0, KnobOff = 0,
        CrossfeedOff = 1, BleedNorm = 2, GearUp = 0, GearDown = 1, FlapsUp = 0, FlapsFull = 3;

    private static bool On(double v) => v > 0.5;
    private static bool Off(double v) => v < 0.5;
    private static Func<double, bool> Is(int n) => v => Math.Abs(v - n) < 0.5;

    /// <summary>
    /// Every phase in flying order. <paramref name="manageYawDamper"/> is the "Manage yaw damper" setting, read
    /// when a step runs: off, the yaw damper steps are left to the Captain.
    /// </summary>
    public static List<C680FoPhase> Build(Func<bool> manageYawDamper) => new()
    {
        BuildPreparation(), BuildApuStart(), BuildBeforeEngineStart(), BuildAfterStart(manageYawDamper),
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

    private static C680FoPhase BuildPreparation()
    {
        const string P = Preparation;
        return new C680FoPhase(P, "Preparation", "Emergency lights, standby power test, batteries, the gear and flap checks and the voice recorder test.")
            .Captain("PR_PREFLIGHT", "Preflight inspection: done. Covers and chocks on the tablet.", null, L(P, "PREFLIGHT INSPECTION"))
            .Captain("PR_CABIN", "Cabin: check.", null, L(P, "CABIN"))
            .Captain("PR_BREAKERS", "Circuit breakers: in.", null, L(P, "CIRCUIT BREAKERS"))
            .Captain("PR_THROTTLES", "Throttles: idle, both RUN/STOP buttons at Stop.",
                s => s.IsOn(E.ThrottlesIdleField) && s.IsOn(E.RunBothStopField), L(P, "THROTTLES"))
            .Set("PR_EMER_LTS", "Emergency lights: arm", "C680_EMER_LTS", EmerLtsArm, L(P, "EMER LTS SWITCH"))
            .Multi("PR_BATT", "Both batteries: on", new[] { ("C680_BATT_L", 1), ("C680_BATT_R", 1) }, E.BattsOnField, On, L(P, "BATT BUTTON(BOTH)"))
            .Check("PR_BATT_VOLTS", "Battery voltage: 24 volts minimum", E.BatteryVoltsField, On, 10, L(P, "BATT VOLTAGE"))
            .Run("PR_STBY", "Standby power: test, then on", X.StandbyTestKey, 1, "C680_STBY_PWR", Is(StandbyOn), L(P, "STBY GYRO"))
            .Multi("PR_ELEC", "Both ELEC buttons: norm", new[] { ("C680_ELEC_L", 1), ("C680_ELEC_R", 1) }, E.ElecNormField, On, L(P, "ELEC BUTTON(BOTH)"))
            .Captain("PR_POWER", "Power source: external power on if available, or run the APU Start flow.", s => s.IsOn(E.PowerSourceField))
            .Check("PR_GEAR", "Landing gear handle: down, three green", E.GearDownLockedField, On, 5)
            .Captain("PR_FLAPS", "Flap handle: agrees with the flap position.", null, L(P, "FLAP HANDLE"))
            .Run("PR_CVR", "Voice recorder test: hold 5 seconds", "C680_CVR_TEST", 1, null, null, L(P, "CVR"))
            .Captain("PR_STAB_TRIM", "Stabilizer trim: check, set for takeoff.", null, L(P, "STABILIZER TRIM"))
            .Captain("PR_AIL_RUD_TRIM", "Aileron and rudder trim: check, set for takeoff.", null, L(P, "AILERON/RUDDER TRIM"))
            .Captain("PR_WARNING", "Warning systems: check. System tests on the MFD touchscreen, Initialization.", null, L(P, "WARNING SYSTEMS"))
            .Captain("PR_SEATS", "Seats and pedals: adjusted.", null, L(P, "SEATS AND PEDALS"))
            .Captain("PR_EFB", "EFB: synced and on.", null, L(P, "EFB"));
    }

    private static C680FoPhase BuildApuStart()
    {
        const string P = ApuStart;
        return new C680FoPhase(P, "APU Start", "The APU started and its generator on line, avionics and interior power, the cabin signs.")
            .Guard("AP_BATT", "Batteries on", E.BattsOnField)
            .Captain("AP_NAV", "NAV lights: on, on the touchscreen Exterior Lights page.", s => s.IsOn("C680_NAV_LT"), L(P, "NAV LIGHTS"))
            .Set("AP_INTERIOR_OFF", "Interior button: off for the battery start", "C680_INTERIOR", 0)
            .LeaveAlone(s => !s.IsPosition(E.PowerSourceField, 0), "A power source is on line: interior left on.")
            .Run("AP_START", "APU: on, then start", X.ApuStartKey, 1, E.ApuRunningField, On, L(P, "APU")).StopOnFailure()
            .Set("AP_GEN", "APU generator: on", "C680_APU_GEN", GenOn, E.ApuGenOnLineField, On, L(P, "APU GEN"))
            .Check("AP_GEN_LINE", "APU generator on line", E.ApuGenOnLineField, On, 20)
            .Captain("AP_BLEED", "APU bleed air and max cool: as desired.", null, L(P, "APU BLEED"))
            .Multi("AP_AVN", "Both avionics buttons: on", new[] { ("C680_AVN_L", 1), ("C680_AVN_R", 1) }, E.AvionicsOnField, On, L(P, "AVN BUTTONS"))
            .Set("AP_INTERIOR", "Interior button: on", "C680_INTERIOR", 1, L(P, "INTERIOR BUTTON"))
            .Captain("AP_INT_LIGHTS", "Interior lights: as required.", null, L(P, "INTERIOR LIGHTS"))
            .Captain("AP_GALLEY", "Galley preparation: as required.", null, L(P, "GALLEY PREPARATION"))
            .Captain("AP_FMS", "FMS: initialized and programmed.", null, L(P, "FMS"))
            .Captain("AP_DEPARTURE", "Departure settings: checked. Takeoff data and V speeds on the MFD touchscreen.", null, L(P, "DEPARTURE SETTINGS"))
            .Multi("AP_SIGNS", "Seat belts and passenger safety: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On, L(P, "CABIN SIGNS"));
    }

    private static C680FoPhase BuildBeforeEngineStart()
    {
        const string P = BeforeEngineStart;
        return new C680FoPhase(P, "Before Engine Start", "Parking brake, lights and signs, APU air off, then both engines started, left first.")
            .Guard("BS_BATT", "Batteries on", E.BattsOnField)
            .Set("BS_PARK", "Parking brake: set", "C680_PARK_BRAKE", 1, L(P, "PARK BRAKE"))
            .Captain("BS_CHOCKS", "Chocks: removed, on the tablet.", null, L(P, "CHOCKS"))
            .Captain("BS_DOOR", "Cabin door: closed, on the tablet.", null, L(P, "CABIN DOOR"))
            .Captain("BS_PAX", "Passenger briefing: complete.", null, L(P, "PAX BRIEFING"))
            .Captain("BS_SEATS", "Seats and seat belts: adjusted and secured.", null, L(P, "SEATS/SEATBELTS"))
            .Captain("BS_WINDOWS", "Cockpit windows: closed.", null, L(P, "COCKPIT WINDOWS"))
            .Set("BS_RECOG", "Recognition light: on", "C680_RECOG", 1, L(P, "GND RECOG&NAV LIGHTS"))
            .Multi("BS_SIGNS", "Seat belts and passenger safety: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On, L(P, "PAX SAFETY"))
            .Captain("BS_EICAS", "Engine indications and CAS: check.", null, L(P, "EICAS"))
            .Captain("BS_FUEL", "Fuel quantity and balance: check.", null, L(P, "FUEL QUANTITY AND BALANCE"))
            .Captain("BS_ATIS", "ATIS, clearance and FMS: as required.", null, L(P, "ATIS/CLEARANCE/FMS"))
            .Set("BS_MAX_COOL", "Max cool: off", "C680_MAX_COOL", 0, L(P, "APU MAX COOL"))
            .Set("BS_APU_BLEED", "APU bleed air: off", "C680_APU_BLEED", 0, L(P, "APU BLEED AIR"))
            .Run("BS_START_L", "Left engine: starter, run at 9 percent N2, wait for idle", X.StartEngineKey, 1, E.LeftRunningField, On).StopOnFailure()
            .Run("BS_START_R", "Right engine: starter, run at 9 percent N2, wait for idle", X.StartEngineKey, 2, E.RightRunningField, On,
                L(P, "ENG START BUTTON")).StopOnFailure();
    }

    private static C680FoPhase BuildAfterStart(Func<bool> manageYd)
    {
        const string P = AfterStart;
        return new C680FoPhase(P, "After Start", "Generators, interior power, control lock, bleed air, crossfeed and the yaw damper.")
            .Guard("AS_RUNNING", "Both engines running", E.EnginesRunningField)
            .Multi("AS_GEN", "Both generators: on", new[] { ("C680_GEN_L", GenOn), ("C680_GEN_R", GenOn) }, E.GensOnLineField, On, L(P, "DC AMPS AND VOLTS"))
            .Captain("AS_BUS_TIE", "Bus tie: verify open.", null, L(P, "BUS TIE BUTTON"))
            .Captain("AS_EXT_PWR", "External power: disconnected.", s => s.IsOn(E.ExternalPowerOffField))
            .Set("AS_INTERIOR", "Interior button: on", "C680_INTERIOR", 1)
            .Set("AS_CONTROL_LOCK", "Control lock: unlocked", "C680_CONTROL_LOCK", 0)
            .Captain("AS_CONTROLS", "Flight controls: free and correct.", null, L(P, "FLIGHT CONTROLS"))
            .Multi("AS_BLEED", "Bleed air knobs and pressure source: norm",
                new[] { ("C680_BLEED_L", BleedNorm), ("C680_BLEED_R", BleedNorm), ("C680_PRESS_SRC", BleedNorm) }, E.BleedNormField, On, L(P, "BLEED AIR SYSTEM"))
            .Set("AS_CROSSFEED", "Fuel crossfeed: off", "C680_CROSSFEED", CrossfeedOff)
            .Captain("AS_APU", "APU: as required.", null, L(P, "APU"))
            .Captain("AS_AP_TEST", "Autopilot: engage, then disengage with the yoke disconnect.")
            .YawDamperOff("AS_YD", manageYd);
    }

    private static C680FoPhase BuildTaxi(Func<bool> manageYd)
    {
        const string P = Taxi;
        return new C680FoPhase(P, "Taxi", "Taxi light and the yaw damper, then your taxi checks in order.")
            .Set("TX_TAXI_LIGHT", "Taxi light: on", "C680_TAXI", 1, L(P, "TAXI LIGHT"))
            .Captain("TX_XPDR", "Transponder: as required, on the touchscreen.", null, L(P, "XPNDR"))
            .YawDamperOff("TX_YD", manageYd)
            .Captain("TX_PARK", "Parking brake: release when ready to taxi.", s => s.IsPosition("C680_PARK_BRAKE", 0))
            .Captain("TX_BRAKES", "Brakes: checked, antiskid on.", null, L(P, "BRAKES"))
            .Captain("TX_NWS", "Nosewheel steering: checked.", null, L(P, "NWS"))
            .Captain("TX_RUDDER_BIAS", "Rudder bias: checked.", null, L(P, "RUDDER BIAS"))
            .Captain("TX_REVERSERS", "Thrust reversers: checked, stowed.", null, L(P, "THRUST REVERSER"))
            .Captain("TX_INSTRUMENTS", "Flight instruments: checked.", null, L(P, "FLIGHT INSTRUMENTS"))
            .Captain("TX_ANTI_ICE", "Engine anti-ice: as required.", null, L(P, "ANTI-ICE (ENGINES)"))
            .Captain("TX_CONFIG", "Flaps set for takeoff, speedbrakes retracted, trims and speeds checked.",
                s => s.IsOn(E.TakeoffFlapsField) && s.IsOn(E.SpeedbrakeRetractedField), L(P, "FLAPS/SPEEDBRAKES/TRIMS/SPEEDS"))
            .Captain("TX_CABIN", "Cabin: ready.", null, L(P, "CABIN"))
            .Captain("TX_BRIEFING", "Crew briefing: completed.", null, L(P, "CREW BRIEFING"));
    }

    private static C680FoPhase BuildLineUp(Func<bool> manageYd)
    {
        const string P = LineUp;
        return new C680FoPhase(P, "Line Up", "Anti-collision lights, the seat belt sign recycled, the yaw damper off for the roll.")
            .Set("LU_ANTI_COLL", "Anti-collision lights: on", "C680_ANTI_COLL", 1, L(P, "ANTI COL"))
            .Sequence("LU_SEAT_BELTS", "Seat belt sign: recycle, on", new[] { ("C680_SEAT_BELTS", 0), ("C680_SEAT_BELTS", 1) }, L(P, "SEAT BELT SIGN"))
            .Captain("LU_RADAR", "Radar and terrain: as required, on the touchscreen.", null, L(P, "RADAR / TERRAIN"))
            .Captain("LU_XPDR", "Transponder: TA/RA, on the touchscreen.", null, L(P, "XPNDR"))
            .Captain("LU_RWY_HDG", "Runway heading: checked.", null, L(P, "RWY HDG"))
            .Captain("LU_FD", "Flight director: heading or NAV, altitude preselect set.", null, L(P, "FLIGHT DIRECTOR"))
            .YawDamperOff("LU_YD", manageYd);
    }

    private static C680FoPhase BuildBeforeTakeoff(Func<bool> manageYd)
    {
        const string P = BeforeTakeoff;
        return new C680FoPhase(P, "Before Takeoff", "Cleared for takeoff: control lock, pitot heat and landing lights.")
            .Set("BT_CONTROL_LOCK", "Control lock: unlocked", "C680_CONTROL_LOCK", 0, L(P, "GUST LOCK"))
            .Multi("BT_PITOT", "Both pitot static heat buttons: on", new[] { ("C680_PITOT_L", 1), ("C680_PITOT_R", 1) }, E.PitotOnField, On, L(P, "PITOT / STATIC"))
            .Multi("BT_LDG_LIGHTS", "Landing lights: on", new[] { ("C680_LDG_L", 1), ("C680_LDG_R", 1) }, E.LandingLightsOnField, On, L(P, "LANDING LIGHTS"))
            .YawDamperOff("BT_YD", manageYd)
            .Check("BT_SPEEDBRAKE", "Speedbrakes retracted", E.SpeedbrakeRetractedField, On, 3)
            .Captain("BT_ANTI_ICE", "Anti-ice: as required.")
            .Captain("BT_EICAS", "Engine indications and CAS: checked.", null, L(P, "EICAS"))
            .Captain("BT_AT", "Autothrottle: as desired.")
            .Captain("BT_TIMER", "Timer: start.", null, L(P, "TIMER"));
    }

    private static C680FoPhase BuildAfterTakeoff()
    {
        const string P = AfterTakeoff;
        return new C680FoPhase(P, "After Takeoff", "Gear up, landing lights off, then the gear confirmed up.")
            .Guard("AT_AIRBORNE", "Airborne", E.AirborneField)
            .Set("AT_GEAR", "Landing gear: up", "C680_GEAR", GearUp)
            .LeaveAlone(s => !s.IsOn(E.AirborneField), "On the ground: landing gear left down.")
            .Captain("AT_FLAPS", "Flaps: up at V2 plus 10 and above 400 feet.", s => s.IsPosition("C680_FLAPS", FlapsUp), L(P, "FLAPS"))
            .Multi("AT_LDG_LIGHTS", "Landing lights: off", new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0) }, E.LandingLightsOffField, On, L(P, "LANDING LIGHTS"))
            .Captain("AT_ANTI_ICE", "Anti-ice: as required.", null, L(P, "ANTI-ICE"))
            .Captain("AT_POWER", "Throttles: MCT.", null, L(P, "CLIMB POWER"))
            .Captain("AT_AP", "Yaw damper, and the autopilot above 400 feet: as desired.")
            // The gear line's own read-only wait, last (FO-13).
            .Check("AT_GEAR_UP", "Landing gear up", E.GearUpField, On, 20, L(P, "LANDING GEAR"));
    }

    private static C680FoPhase BuildClimb()
    {
        const string P = Climb;
        return new C680FoPhase(P, "Climb", "Passing 10,000 feet: recognition and taxi lights off. The APU off before flight level 300.")
            .Captain("CL_ALTIMETERS", "Altimeters: standard at the transition altitude, cross-checked.", null, L(P, "ALTIMETERS"))
            .Captain("CL_PRESS", "Pressurization: checked.", null, L(P, "PRESSURIZATION"))
            .Multi("CL_LIGHTS", "Recognition and taxi lights: off", new[] { ("C680_RECOG", 0), ("C680_TAXI", 0) }, E.RecogTaxiOffField, On, L(P, "RECOG / TAXI LIGHTS"))
            .Captain("CL_SIGNS", "Cabin signs: as required.", null, L(P, "CABIN SIGNS"))
            .Set("CL_APU", "APU: off, before flight level 300", "C680_APU_KNOB", KnobOff);
    }

    private static C680FoPhase BuildDescent()
    {
        const string P = Descent;
        return new C680FoPhase(P, "Descent", "Your descent preparation in order, then the cabin signs and the recognition and taxi lights on.")
            .Captain("DS_PRESS", "Pressurization: landing elevation set, on the MFD touchscreen.", null, L(P, "PRESSURIZATION"))
            .Captain("DS_ANTI_ICE", "Anti-ice: as required.", null, L(P, "ANTI-ICE"))
            .Captain("DS_APU", "APU: start as desired, below flight level 200 and 250 knots.")
            .Captain("DS_SPEEDS", "Speed bugs and nav aids: set.", null, L(P, "SPEEDBUGS / NAV AIDS"))
            .Captain("DS_BRIEFING", "Approach briefing: completed.", null, L(P, "APPROACH BRIEFING"))
            .Captain("DS_EFB", "EFB: stowed.", null, L(P, "EFB"))
            .Captain("DS_ALTIMETERS", "Altimeters: local pressure at the transition level.")
            .Multi("DS_SIGNS", "Seat belts and passenger safety: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On, L(P, "CABIN SIGNS"))
            .Multi("DS_LIGHTS", "Recognition and taxi lights: on", new[] { ("C680_RECOG", 1), ("C680_TAXI", 1) }, E.RecogTaxiOnField, On, L(P, "RECOG / TAXI LIGHTS"));
    }

    private static C680FoPhase BuildApproach()
    {
        const string P = Approach;
        return new C680FoPhase(P, "Approach", "Crossfeed off and the cabin signs on, with your approach checks in order.")
            .Captain("AR_DATA","Landing data: confirm. VAPP and VREF, minimums set.")
            .Captain("AR_ALTIMETERS","Altimeters: set and cross-checked.", null, L(P, "ALTIMETERS"))
            .Set("AR_CROSSFEED","Fuel crossfeed: off", "C680_CROSSFEED", CrossfeedOff)
            .Multi("AR_SIGNS","Seat belts and passenger safety: on", new[] { ("C680_SEAT_BELTS", 1), ("C680_PAX_SAFETY", 1) }, E.SignsOnField, On)
            .Captain("AR_PRESS","Cabin pressure: checked.", null, L(P, "CABIN PRESSURE"))
            .Captain("AR_FLAPS","Flaps: as required.")
            .Captain("AR_CABIN","Cabin: ready.", null, L(P, "CABIN"));
    }

    private static C680FoPhase BuildBeforeLanding()
    {
        const string P = BeforeLanding;
        return new C680FoPhase(P, "Before Landing", "Gear down, landing lights on, then the gear confirmed down and locked.")
            .Set("BL_GEAR", "Landing gear: down", "C680_GEAR", GearDown)
            .Captain("BL_FLAPS", "Flaps: full.", s => s.IsPosition("C680_FLAPS", FlapsFull), L(P, "FLAPS"))
            .Check("BL_SPEEDBRAKE", "Speedbrakes retracted", E.SpeedbrakeRetractedField, On, 3, L(P, "SPEEDBRAKES"))
            .Captain("BL_SPEED", "Speed knob: manual. Airspeed VREF, or VREF plus 3 with the autothrottle.")
            .Captain("BL_GA_ALT", "Go-around altitude: set.", null, L(P, "GO-AROUND ALTITUDE"))
            .Captain("BL_EICAS", "Engine indications and CAS: checked.", null, L(P, "EICAS"))
            .Captain("BL_ANTI_ICE", "Anti-ice: as required.", null, L(P, "ANTI-ICE"))
            .Multi("BL_LDG_LIGHTS", "Landing lights: on", new[] { ("C680_LDG_L", 1), ("C680_LDG_R", 1) }, E.LandingLightsOnField, On, L(P, "LANDING LIGHTS"))
            .Captain("BL_AP", "Autopilot: disengage before the minimum use height. Yaw damper: off before landing.")
            // The gear line's own read-only wait, last (FO-13).
            .Check("BL_GEAR_DOWN", "Landing gear down, three green", E.GearDownLockedField, On, 20, L(P, "LANDING GEAR"));
    }

    private static C680FoPhase BuildAfterLanding(Func<bool> manageYd)
    {
        const string P = AfterLanding;
        return new C680FoPhase(P, "After Landing", "Anti-ice and pitot heat off, lights off, flaps up, the yaw damper off for taxi.")
            .Guard("AL_GROUND", "On the ground", E.OnGroundField)
            .Captain("AL_REVERSERS", "Thrust reversers: stowed.")
            .Captain("AL_SPEEDBRAKE", "Speedbrakes: retract.", s => s.IsOn(E.SpeedbrakeRetractedField), L(P, "SPEEDBRAKES"))
            .YawDamperOff("AL_YD", manageYd)
            .Multi("AL_WING_AI", "Wing anti-ice: off", new[] { ("C680_AI_WING_L", 0), ("C680_AI_WING_R", 0) }, E.WingAntiIceOffField, On, L(P, "ANTI-ICE"))
            .Multi("AL_PITOT", "Both pitot static heat buttons: off", new[] { ("C680_PITOT_L", 0), ("C680_PITOT_R", 0) }, E.PitotOffField, On, L(P, "PITOT / STATIC"))
            .Multi("AL_LIGHTS", "Landing and recognition lights: off",
                new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0), ("C680_RECOG", 0) }, E.LandingLightsOffField, On, L(P, "LANDING / RECOG LIGHTS"))
            .Set("AL_ANTI_COLL", "Anti-collision lights: off", "C680_ANTI_COLL", 0, L(P, "ANTI COLL LIGHTS"))
            .Captain("AL_RADAR", "Radar: standby, on the touchscreen.", null, L(P, "RADAR"))
            .Captain("AL_XPDR", "Transponder: as required.", null, L(P, "XPNDR"))
            .Set("AL_FLAPS", "Flaps: up", "C680_FLAPS", FlapsUp, L(P, "FLAPS"))
            .Captain("AL_TRIMS", "Trims: neutral.", null, L(P, "TRIMS"))
            .Captain("AL_APU", "APU: start as required.", null, L(P, "APU"));
    }

    private static C680FoPhase BuildParking()
    {
        const string P = Parking;
        return new C680FoPhase(P, "Parking", "Parking brake, anti-ice off, both engines stopped, lights and signs off.")
            .Guard("PK_GROUND", "On the ground", E.OnGroundField)
            .Set("PK_PARK", "Parking brake: set", "C680_PARK_BRAKE", 1, L(P, "PARKING BRAKE"))
            .Set("PK_TAXI_LIGHT", "Taxi light: off", "C680_TAXI", 0, L(P, "TAXI LIGHT"))
            .Captain("PK_THROTTLES", "Throttles: idle. Two minutes at idle before shutdown.", s => s.IsOn(E.ThrottlesIdleField))
            .Multi("PK_ANTI_ICE", "All anti-ice: off",
                new[] { ("C680_PITOT_L", 0), ("C680_PITOT_R", 0), ("C680_AI_WING_L", 0), ("C680_AI_WING_R", 0), ("C680_AI_ENG_L", 0), ("C680_AI_ENG_R", 0) },
                E.AntiIceOffField, On)
            .Multi("PK_RUN_STOP", "Both RUN/STOP buttons: stop", new[] { ("C680_RUN_L", 0), ("C680_RUN_R", 0) }, E.RunBothStopField, On, L(P, "POWER LEVERS"))
            .LeaveAlone(s => !s.IsOn(E.OnGroundField), "Not on the ground: engines left running.")
            .Set("PK_RECOG", "Recognition light: off", "C680_RECOG", 0, L(P, "GND RECOG"))
            .Multi("PK_SIGNS", "Seat belts and passenger safety: off", new[] { ("C680_SEAT_BELTS", 0), ("C680_PAX_SAFETY", 0) }, E.SignsOffField, On, L(P, "CABIN SIGNS"))
            .Captain("PK_XPDR", "Transponder: standby, on the touchscreen.", null, L(P, "TRANSPONDER"))
            .Captain("PK_CHOCKS", "Chocks: in place, on the tablet.", null, L(P, "CHOCKS"))
            .Captain("PK_PARK_RELEASE", "Parking brake: released once the chocks are in.", null, L(P, "PARKING BRAKE", 2));
    }

    private static C680FoPhase BuildShutdown()
    {
        const string P = Shutdown;
        return new C680FoPhase(P, "Shutdown", "Avionics, interior and standby power, the APU and the lights off, then the batteries 30 seconds later.")
            .Guard("SD_GROUND", "On the ground", E.OnGroundField)
            .Guard("SD_STOPPED", "Engines stopped", E.EnginesStoppedField, 120)
            .Multi("SD_AVN", "Both avionics buttons: off", new[] { ("C680_AVN_L", 0), ("C680_AVN_R", 0) }, E.AvionicsOffField, On, L(P, "AVIONICS BUTTONS"))
            .Set("SD_INTERIOR", "Interior button: off", "C680_INTERIOR", 0, L(P, "INTERIOR BUTTON"))
            .Set("SD_EMER_LTS", "Emergency lights: off", "C680_EMER_LTS", EmerLtsOff, L(P, "EMER LTS"))
            .Set("SD_STBY", "Standby power: off", "C680_STBY_PWR", StandbyOff, L(P, "STBY POWER SWITCH"))
            .Captain("SD_RADAR", "Radar: off, on the touchscreen.", null, L(P, "RADAR"))
            .Set("SD_APU", "APU: off", "C680_APU_KNOB", KnobOff, L(P, "APU"))
            .Multi("SD_LIGHTS", "Exterior lights: off",
                new[] { ("C680_LDG_L", 0), ("C680_LDG_R", 0), ("C680_TAXI", 0), ("C680_RECOG", 0), ("C680_PULSE", 0), ("C680_ANTI_COLL", 0), ("C680_WING_LT", 0), ("C680_TAIL_FLOOD", 0) },
                E.ExteriorLightsOffField, On)
            .Captain("SD_NAV", "NAV lights: off, on the touchscreen Exterior Lights page.", s => s.IsPosition("C680_NAV_LT", 0), L(P, "NAV LIGHTS"))
            .Wait("SD_WAIT", "Waiting 30 seconds before the batteries", 30)
            .Multi("SD_BATT", "Both batteries: off", new[] { ("C680_BATT_L", 0), ("C680_BATT_R", 0) }, E.BattsOffField, On, L(P, "BAT 1+2"))
            .LeaveAlone(s => !s.IsOn(E.ParkedField), "Not parked with the engines stopped: batteries left on.")
            .Captain("SD_COVERS", "Control lock, covers and chocks: as required.");
    }
}
