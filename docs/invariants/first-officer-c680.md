# First Officer rules: Skyward Citation Sovereign+ (C680) — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/first-officer-c680.md`. Background: [first-officer.md](../first-officer.md), "Skyward Citation Sovereign+", and [citation680.md](../citation680.md).

## FOC-1

Added 2026-12-07 (the C680 First Officer). `C680FoActionExecutor.Apply` writes every control through `SkywardC680Definition.HandleUIVariableSet`, the method the panels call. That method builds each write in `C680Commands` in the running simulator's form ([C680-1], [C680-21]): the B: inputs on MSFS 2024, their K:/L: code on MSFS 2020, the conditional toggles, the held tests. A First Officer that wrote a control its own way would be right on one simulator and wrong on the other. A key the definition does not have is refused with a log line; so is one it does not claim.

The step's narration is the one voice: the write runs under `ScreenReaderAnnouncer.OwnerMute` and the row is marked through `SkywardC680Definition.UiEchoMark` (MainForm's `SuppressUiEcho`, set when the C680 becomes the current aircraft). `SpeakingKeys` are the exceptions: the gear handle's refusal and the voice recorder test's "done". A line the definition speaks later from its own timers (a settled reading, a press confirmation) is not covered by the mute; that double speech is known and left for later (owner's rule: operability before polish).

Pinned by `C680FoStructureTests.Every_control_a_step_writes_is_a_definition_variable_or_a_composite`. Not unit-tested: that each write lands in the sim (CORE-5).

## FOC-2

Added 2026-12-07. The package ships its checklists as data: `html_ui/Pages/VCockpit/Instruments/C680/EFB/checklists.json`, with the lists `normal_short`, `normal`, `abnormal` and `emergency`. `C680ChecklistFile.LoadShortNormal` finds the file under the same package roots the DA40's checklist reader uses and reads `normal_short` when the window opens, so a vendor update reaches the First Officer with the aircraft.

`C680FoReadback.Build` makes one `*_CL` group per checklist, its id and name from the checklist's own title, so a checklist the vendor adds appears without a code change. A line's id is its checklist and its own words (`LineId`, with an occurrence number where a checklist lists a subject twice: Parking's two parking brake lines). A flow step names the lines it delivers that way; a vendor rename only loses that link, and the line reads as a Captain line, never as a wrong tick. Dividers, notes and tables are Informational lines. No read-back line carries an action (FO-3).

The owner chose the lists on 2026-12-07: the short card is the read-back, the full normal list is what the flows spell out. The abnormal and emergency lists, the exterior inspections, go-around, quick turn, APU in-flight start, turbulent air and delay before flight are NOT in the First Officer; no merged First Officer has such lists, and they stay readable on the tablet (Shift+T).

Pinned by `C680FoReadbackTests` and, where the package is installed, `C680FoStructureTests.Every_link_names_a_line_of_the_installed_aircrafts_checklists_when_the_package_is_here` (it passes with no package, as on CI).

## FOC-3

Added 2026-12-07. `C680FoPhase` is the DA40 profile's builder: one object per phase, turned into both the flow and the action group, so an action line cannot exist without the step that delivers it (FO-7). The 15 phases are the short card's 15 checklists, under its titles and in its order; a phase's id is what `C680FoReadback.GroupId` makes of that title, which is how a phase finds its read-back.

The owner asked (2026-12-07) that a flow contain the steps the pilot is expected to take, called out in their place. So a Captain item is a `Captain` step and line inside the sequence, with a `done` condition where the aircraft can say it is already so (the throttles at idle, the flaps at a takeoff setting).

A flow runs in any normal condition at the pilot's discretion: a step already done is "Already set", and a source the pilot chose (external power or the APU) is left as it is. A flow refuses only a real ordering fault, with a read-only check that stops it before it writes (FO-25): APU Start and Before Engine Start need the batteries on; After Takeoff needs the aircraft airborne; After Landing, Parking and Shutdown need it on the ground; Shutdown also waits for both engines to read stopped. The RUN/STOP and battery ticks are left alone outside that state.

Pinned by `C680FoStructureTests`.

## FOC-4

Added 2026-12-07. What the First Officer leaves to the Captain, and why:

- The throttles and the reverser levers; the takeoff and landing flap settings (speed-limited, and no SimBrief flap setting is read for this aircraft); the speedbrake handle; the parking brake's release (the aircraft rolls).
- Everything on a touchscreen: NAV lights, the transponder mode and code, radar, the FMS, V speeds, landing elevation, minimums (FO-2; the transponder mode and NAV lights are not settable by event, [C680-15]).
- External power: the EXT PWR button is a toggle that needs the cart placed.
- The fuel boost pumps: the list says NORM and the panel names only Off and On; which is NORM is not measured.
- Everything the list leaves "as required" or "as desired": anti-ice, APU bleed and max cool, autothrottle, and the APU after start. The owner decided the last on 2026-12-07: airliner procedures switch the APU off after start, the Sovereign+'s list does not, and the Captain decides. The Climb flow switches it off ("APU Knob, prior to climb above FL300: OFF"), the one firm line.

The flaps come up in After Landing (on the ground) and the gear handle moves in After Takeoff and Before Landing; each gear line is confirmed by its own read-only wait, last in its flow (FO-13).

## FOC-5

Added 2026-12-07. With the yaw damper on, the vendor's servo holds the rudder and the rudder does not steer the nosewheel ([C680-50]). The owner flies with rudder only, no tiller, and asked for a First Officer setting, since the yaw damper is not a checklist item on the short card: `UserSettings.FOManageYawDamperEnabled` ("Manage yaw damper (Citation Sovereign+)", default on).

On: the flows switch it off where the owner's flow notes have it (After Start, Taxi, Line Up, Before Takeoff, After Landing), and `C680FoAutoManager` switches it off for a landing, as the aircraft's Before Landing list orders it (autopilot off before its minimum use height, then the yaw damper before landing): on an approach (below 1,500 ft above the ground, descending, gear handle down) as soon as the autopilot reads off, once per approach; and at touchdown if it is still on. Off: nothing touches it and the flow steps say "Yaw damper left to you."

It is never switched off in the air while the autopilot reads engaged, or is unread: engaging the autopilot forces the yaw damper on, and whether switching the yaw damper off takes the autopilot with it is NOT measured on this aircraft (to measure). Touchdown ignores the autopilot: on the runway the rudder matters more.

The minimum use height itself is not in the package's checklists and was not found; the design does not need it, because the First Officer follows the pilot's own disconnect.

Pinned by `C680YawDamperLandingTests` and `C680FoStructureTests.The_apu_after_start_is_the_captains_and_the_yaw_damper_steps_follow_the_setting`. Not checked in the sim.

## FOC-6

Added 2026-12-07. An engine start is one composite step (`C680FoActionExecutor.StartEngineKey`), the aircraft's Starting Engines list: the starter button, RUN/STOP to Run at 9 percent N2 (`RunAtN2`), then a wait until the engine burns with the starter dropped out ("ENGINE STARTER Button: Light Extinguished"). The list's abort lines are the failure paths: N2 not at 9 percent within 40 seconds, or no running engine within 105 seconds of Run (90 seconds to stabilized idle plus the 15 seconds to light-up). On either, on the flow's Stop and on the window's close, `AbortStart` presses STARTER DISENG and sets RUN/STOP to Stop, and the flow stops. The timings are the list's figures, not measurements; the start has not been run in the sim yet.

The APU start (`ApuStartKey`) sets the knob to On, waits three seconds, sets Start (which springs back to On) and waits up to 90 seconds for 95 percent RPM.
