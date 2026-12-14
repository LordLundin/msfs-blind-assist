# First Officer rules: Skyward Citation Sovereign+ (C680) — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/first-officer-c680.md`. Background: [first-officer.md](../first-officer.md), "Skyward Citation Sovereign+", and [citation680.md](../citation680.md).

## FOC-1

Added 2026-12-07 (the C680 First Officer). `C680FoActionExecutor.Apply` writes every control through `SkywardC680Definition.HandleUIVariableSet`, the method the panels call. That method builds each write in `C680Commands` in the running simulator's form ([C680-1], [C680-21]): the B: inputs on MSFS 2024, their K:/L: code on MSFS 2020, the conditional toggles, the held tests. A First Officer that wrote a control its own way would be right on one simulator and wrong on the other. A key the definition does not have is refused with a log line; so is one it does not claim.

The step's narration is the one voice: the write runs under `ScreenReaderAnnouncer.OwnerMute` and the row is marked through `SkywardC680Definition.UiEchoMark` (MainForm's `SuppressUiEcho`, set when the C680 becomes the current aircraft). `SpeakingKeys` are the exceptions: the gear handle's refusal and the voice recorder test's "done". A line the definition speaks later from its own timers (a settled reading, a press confirmation) is not covered by the mute; that double speech is known and left for later (owner's rule: operability before polish).

Pinned by `C680FoStructureTests.Every_control_a_step_writes_is_a_definition_variable`. Not unit-tested: that each write lands in the sim (CORE-5).

## FOC-2

Added 2026-12-07. The package ships its checklists as data: `html_ui/Pages/VCockpit/Instruments/C680/EFB/checklists.json`, with the lists `normal_short`, `normal`, `abnormal` and `emergency`. `C680ChecklistFile.LoadShortNormal` finds the file under the same package roots the DA40's checklist reader uses and reads `normal_short` when the window opens, so a vendor update reaches the First Officer with the aircraft.

`C680FoReadback.Build` makes one `*_CL` group per checklist, its id and name from the checklist's own title, so a checklist the vendor adds appears without a code change. A line's id is its checklist and its own words (`LineId`, with an occurrence number where a checklist lists a subject twice: Parking's two parking brake lines). A flow step names the lines it delivers that way; a vendor rename only loses that link, and the line reads as a Captain line, never as a wrong tick. Dividers, notes and tables are Informational lines. No read-back line carries an action (FO-3).

The owner chose the lists on 2026-12-07: the short card is the read-back, the full normal list is what the flows spell out. The abnormal and emergency lists, the exterior inspections, go-around, quick turn, APU in-flight start, turbulent air and delay before flight are NOT in the First Officer; no merged First Officer has such lists, and they stay readable on the tablet (Shift+T).

Pinned by `C680FoReadbackTests` and, where the package is installed, `C680FoStructureTests.Every_link_names_a_line_of_the_installed_aircrafts_checklists_when_the_package_is_here` (it passes with no package, as on CI).

## FOC-3

Added 2026-12-07. `C680FoPhase` is the DA40 profile's builder: one object per phase, turned into both the flow and the action group, so an action line cannot exist without the step that delivers it (FO-7). The 15 phases are the short card's 15 checklists, under its titles and in its order; a phase's id is what `C680FoReadback.GroupId` makes of that title, which is how a phase finds its read-back.

The owner asked (2026-12-07) that a flow contain the steps the pilot is expected to take, called out in their place. So a Captain item is a `Captain` step and line inside the sequence, with a `done` condition where the aircraft can say it is already so (the throttles at idle, the flaps at a takeoff setting).

A flow runs in any normal condition at the pilot's discretion: a step already done is "Already set", and a source the pilot chose (external power or the APU) is left as it is. A flow refuses only a real ordering fault, with a read-only check that stops it before it writes (FO-25): APU Start and Engine Start need the batteries on; After Takeoff needs the aircraft airborne; After Landing, Parking and Shutdown need it on the ground; Shutdown also waits for both engines to read stopped. The RUN/STOP and battery ticks are left alone outside that state.

Pinned by `C680FoStructureTests`.

## FOC-4

Added 2026-12-07, reworked 2026-12-09 with the owner. The First Officer is there to lower the pilot's workload in the busy phases (line-up, takeoff, approach, landing, taxi), not to copy a two-crew workflow. The pilot runs a flow and keeps working while it runs, so anything the First Officer can do realistically and without slowing the pilot is its own. What it leaves to the Captain, and why:

- The throttles and the reverser levers; the takeoff and landing flap settings (speed-limited, and no SimBrief flap setting is read for this aircraft); the parking brake handle, set and released (the aircraft rolls).
- The touchscreen entries the pilot programs: the FMS, V speeds, landing elevation, minimums (FO-2), and the transponder mode in Taxi ("as required").
- External power: the EXT PWR button is a toggle that needs the cart placed. On a GPU start the Captain disconnects it in Engine Start, before the starts (`BS_EXT_PWR`); on MSFS 2020 the GPU breaks the electrical system, and the Preparation line says so.
- The fuel boost pumps: the list says NORM and the panel names only Off and On; which is NORM is not measured.
- Everything the list leaves "as required" or "as desired": anti-ice, autothrottle, and the APU after start. The owner decided the last on 2026-12-07: airliner procedures switch the APU off after start, the Sovereign+'s list does not, and the Captain decides. The Climb flow switches it off ("APU Knob, prior to climb above FL300: OFF"), the one firm line.
- What only the pilot's hands and eyes test: the brakes and nosewheel steering as the aircraft starts rolling, the flight instruments (no flag is read).

The First Officer's since 2026-12-09: the speedbrake handle to 0 in Before Landing and After Landing (always the same value); the aileron and rudder trims to zero and the stabilizer into the takeoff band after landing (`StabTakeoffDegrees`, the band's middle); the APU bleed on in APU Start; and read-only checks that speak up when they do not hold (the bus tie open after start, the takeoff configuration, antiskid, rudder bias and reversers at taxi, the speedbrakes and stabilizer at line-up). Captain items sit together at the top or bottom of a flow; a guard still comes first (FO-25) and a gear line's read-only wait still last (FO-13).

The touchscreen items, the First Officer's since 2026-12-09: NAV lights on and off, the transponder TA/RA at Line Up and 0000 and standby in Parking, the radar to weather at Line Up, standby after landing and off at shutdown. The owner programs the MFD touchscreen while a flow runs, so the First Officer NEVER presses a touchscreen page: it writes what the page would. NAV lights are the stock `K:NAV_LIGHTS_SET`, which the MFD plugin intercepts and applies; the transponder mode is the SimVar `TRANSPONDER STATE:1`, written (the `XPNDR_STATE_SET` event did nothing); the squawk is `K:XPNDR_SET`. The traffic mode and the radar live only as Working Title user settings shared between the displays, and are sent on the avionics event bus over the MFD view BA already holds ([C680-4], `C680AvionicsSettings`). Touchscreen TA/RA is its "Auto" mode: the transponder at Altitude and the traffic mode Auto, in that order, since any other transponder mode resets the traffic mode to Standby. Each was measured live on MSFS 2020 on 2026-12-09, the touchscreen showing the value sent; MSFS 2024 is not measured (there the plugin does not re-send the NAV event). The write rows are `SkywardC680Definition.FirstOfficerWriteKeys`, on no panel; nothing reads the radar or traffic mode back, so those steps always send.

## FOC-5

Added 2026-12-07. With the yaw damper on, the vendor's servo holds the rudder and the rudder does not steer the nosewheel ([C680-50]). The owner flies with rudder only, no tiller, and asked for a First Officer setting, since the yaw damper is not a checklist item on the short card: `UserSettings.FOManageYawDamperEnabled` ("Manage yaw damper (Citation Sovereign+)", default on).

On: the flows switch it off where the owner's flow notes have it (Taxi, Line Up, Before Takeoff, After Landing; After Start's was dropped on 2026-12-09, as its autopilot test turns the yaw damper back on), and `C680FoAutoManager` switches it off for a landing, as the aircraft's Before Landing list orders it (autopilot off before its minimum use height, then the yaw damper before landing): on an approach (below 1,500 ft above the ground, descending, gear handle down) as soon as the autopilot reads off, once per approach; and at touchdown if it is still on. Off: nothing touches it and the flow steps say "Yaw damper left to you."

It is never switched off in the air while the autopilot reads engaged, or is unread: engaging the autopilot forces the yaw damper on, and whether switching the yaw damper off takes the autopilot with it is NOT measured on this aircraft (to measure). Touchdown ignores the autopilot: on the runway the rudder matters more.

The minimum use height itself is not in the package's checklists and was not found; the design does not need it, because the First Officer follows the pilot's own disconnect.

Pinned by `C680YawDamperLandingTests` and `C680FoStructureTests.The_apu_after_start_is_the_captains_and_the_yaw_damper_steps_follow_the_setting`. Not checked in the sim.

## FOC-6

Added 2026-12-07; since 2026-12-09 no step hides a sequence (owner: "don't obfuscate it"). An engine start is four rows of the Engine Start flow (the card's Before Engine Start), the aircraft's Starting Engines list: the starter button; the wait for 9 percent N2 (`C680FoProcedures.RunAtN2`, 40 seconds, run only when the starter was pressed this run); RUN/STOP to Run; the wait until the engine burns with the starter dropped out ("ENGINE STARTER Button: Light Extinguished", 105 seconds: 90 to stabilized idle plus 15 to light-up). Each stops the flow on failure. The executor keeps a starter a flow step pressed (`C680FoActionExecutor.Starters`) with that run's Stop; when that same run is stopped (a Stop, a start row that failed, or the window closed mid-run), `AbortStart` presses STARTER DISENG and sets RUN/STOP to Stop, unless that engine reads running, and says the start was abandoned (`ShouldAbortStart`). A run that finished, a later flow's stop, the window closed after the start, and a checklist tick's press never do: until 2026-12-10 the press was remembered for the whole flight, so a flow stopped after Parking, or after an engine lost in flight, set that engine's RUN/STOP to Stop. The timings are the list's figures, not measurements; the start has not been run in the sim yet.

The APU start is rows too: the knob to On, a 3-second wait, Start (which springs back to On), and the wait for 95 percent RPM (90 seconds, stopping the flow). The standby power test is Test (the definition holds it three seconds and lets it spring to Off), the wait for Off, then On.

Pinned by `C680FoStructureTests.An_engine_start_is_its_own_rows_each_stopping_the_flow_and_its_waits_follow_the_starter`.

## FOC-7 (retired: the owner made the parking brake a Captain item, 2026-12-14; a pushback start has it released)

- **The aux hydraulic pump for a cold parking brake is the First Officer's, and bounded.** Cold and dark the brakes have no hydraulic pressure: the handle set gives the caution PARK BRAKE LOW PRESS and `C680_PARK_BRAKE_STATE` stays Released, so Engine Start's "Parking brake holding" guard (StopOnFailure) stopped the flow (live flight 2026-12-10, 16:00). The measured fix: AUX HYD PUMP on, 2700 psi, the brake Held. Engine Start now has three flow-only rows just before that guard (`C680FoProcedures.AuxPumpForParkBrake`): the pump on, made only when the brake reads definitively released and the pump does not read on (`AuxPumpNeeded`; otherwise a SILENT skip through FO-20's null target, so a brake already holding adds nothing and a pump the pilot runs stays the pilot's); a wait for Held of at most `AuxPumpBrakeWaitSeconds` (60 s since 2026-12-13, was 45; Skip policy), which 10 s in (`ParkBrakePromptSeconds`) asks the Captain to hold the toe brakes and set the brake again (`FlowStep.CaptainPromptText`: the aircraft holds on pressure only when the handle was last set with the toe brakes pressed, measured 2026-12-13) and waits on; and the pump off. The wait and the off run only when the on was sent this run (`RunOnlyIfSent`). The guard then judges the brake as before.
- **Never longer than about a minute** (owner, 2026-12-10: the pump warns after two minutes of running). So the rows have no action lines (`C680FoPhase.SetWhen`): a tick could switch the pump on with nothing to switch it off. The executor remembers a pump a flow switched on with that run's Stop (`C680FoActionExecutor.AuxPumpKey`) until a write switches it off; a run stopped in between (its Stop, a failed step, the window closed) has `ReleaseAuxPump` switch it off and say "Aux hydraulic pump off."
- The parking brake handle stays the Captain's (FOC-4, "BS_PARK"); the handle may be set before or after the pump (both held live).
- To measure in the sim: whether the brake stays Held once the pump is off before the engines run.

Pinned by `C680FoStructureTests.A_cold_parking_brake_gets_the_aux_pump_on_a_bounded_wait_and_the_pump_off_before_the_holding_guard` and `The_aux_pump_goes_on_only_for_a_brake_read_released`.
