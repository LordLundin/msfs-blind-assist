# Skyward Citation Sovereign+ (C680) rules — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/citation680.md`, which Claude Code loads when it reads matching code. Background: [citation680.md](../citation680.md). The text is taken from that document.

## C680-1

- **Every write is built in one place.** `C680Commands.For(key, value, sim)` returns the calculator strings the cockpit's own click code runs, guard covers included, in the running simulator's form ([C680-21]), and is pinned by tests. Rules that hold everywhere: a combo shows the aircraft's live switch position (on MSFS 2020 the GEN and APU GEN controls, having none to read, show the line and are named for it); a spring-loaded position springs back as it does in the cockpit (STBY PWR TEST is held three seconds, GEN and APU GEN RESET return to OFF); a guarded control acts only with its cover open (DUMP, the hydraulic switches, rudder bias, every fire button); a momentary button is the press and release the model itself makes. MSFSBA sends the pilot's input and lets the model decide: when the model keeps the gear handle down (the anti-retraction solenoid is not energised), MSFSBA says so. → [citation680.md](../citation680.md)

## C680-2

- **The vendor plugin intercepts several stock events** (generators, APU generator, autopilot disconnect, autothrottle, pitch trim) and keeps some switch state privately. On MSFS 2024 the generator and APU generator switches are driven through their own input events (`B:ELECTRICAL_Alternator_n_On|Off|Reset`, `B:ELECTRICAL_APU_Generator_1_Set`; on MSFS 2020 those do nothing from MobiFlight, so their own SET events go out instead, [C680-21]), and the bus lines they close (`LINE CONNECTION ON:n`) say whether each is on line on MSFS 2024. MSFS 2020 has no lines (the name is refused): there the bus-connection mirrors the vendor's SOV_Logic.xml writes (`L:SW_SOV_L_ELEC_BUS_TO_GEN` …) say it, see [C680-18]. → [citation680.md](../citation680.md)

## C680-3

- **Switch positions the app cannot read are mirrored.** A SimConnect data definition cannot read a `B:` input-event value or a named circuit, so `C680SwitchMirror` runs one calculator string per continuous-batch cycle (about once a second) that copies them into `L:MSFSBA_C680_*`: the GEN, APU GEN and Cabin Internet switches, the DUMP cover, the two master lamps (active and not yet acknowledged, as the glareshield draws them), the course each PFD shows, and the AUX HYD PUMP's circuit switch (circuit 81 on MSFS 2020, 120 on 2024, `C680ElectricalSources.AuxHydPumpCircuit`, added by `CodeFor(sim)`). → [citation680.md](../citation680.md)

## C680-4

- **Every display is HTML on the Coherent debugger** (port 19999): two PFDs, the MFD, four touchscreen controllers (GTC 1 pilot PFD, 2 left MFD, 3 right MFD, 4 copilot PFD), the standby instrument, the vendor EFB, a cabin display. Each view accepts ONE inspector socket, so each MSFSBA window owns its view's client; the definition holds the one MFD client the FMA monitor ([C680-19]), the engine strip and the synoptic reader share, and the vendor EFB's client (`CoherentPmdgEfbClient.ForC680()`), which the shared tablet window (`FbwEfbForm`, Shift+T) uses and which stays open, idle, while that window is hidden, until the aircraft is switched. The agents (`coherent-gtc-agent.js`, `coherent-c680-cas-agent.js`, `coherent-c680-mfd-agent.js`) are ES5, installed by `CoherentDisplayClient`; `coherent-c680-efb-agent.js` is ES5, installed by `CoherentPmdgEfbClient`. None needs a Community package or a sim restart. → [citation680.md](../citation680.md)

## C680-5

- **Speed target.** The G3000 has two speed sources. In FMS mode it computes the FLC speed from the performance plan and silently refuses every typed target (the target sat at 80 knots whatever was entered — measured airborne). Ctrl+S, the panel entry and the autopilot window therefore switch the source to Manual before setting the target, the same thing pressing the speed knob does on the real aircraft; the "Speed Source" switch (FMS / Manual) is on the Autopilot panel and in the Ctrl+P window. → [citation680.md](../citation680.md)

## C680-6

- Liveness is per `.gtc-view`: skip `hidden`, `occlude-hidden` and any `-close-…animation` class, AND every view but the topmost live popup when one is open (overlay-stack popups above main-stack ones, last in the DOM on top). Audio & Radios slides over PFD Home without marking Home at all, so class checks alone are not enough. Rect checks are useless: the slid-away page keeps a 480-px rect at x = -480. A press reads the new page after 400 ms. (Measured 2026-09-15.) → [citation680.md](../citation680.md)

## C680-7

- Labels and text rows are built from TEXT NODES, not leaf elements — "4000<span>FT</span>" lost its number and "EGNX" "-" "EKCH" (adjacent text nodes) needs joining with no separator, while "Wind REQ<br>ALT" keeps its space. → [citation680.md](../citation680.md)

## C680-8

- A flight-plan leg is ONE row, its waypoint button labelled with the whole leg and marked " (menu)" when it has boxes. Its altitude and FPA/speed boxes are kept in `A._buttons` AFTER every listed button (bar "sub"), never listed, so listed indices stay dense. The window's context menu (Applications key / Shift+F10) asks `A.legBoxes(label)` for "Altitude: …" / "Speed and angle: …" (`legSummary(item, "alt" | "spd")`, "none" when empty) and presses one with `A.legBox(label, kind)`: by the leg's LABEL, read fresh, because the list's indices go stale between polls. The boxes' touch buttons have no text, which is why they are named from the leg.
- History (2026-12-03): the A / S keys over a `{alt=N;spd=M}` suffix were replaced by rows under each leg, which took too much room; the user then chose one row per leg with a context menu.
- The meaning of the altitude display comes from the WT G3000 v2 source (`FlightPlanLegData.isAltitudeCyan` / `altDescDisplay`): cyan = designated, `-unused` = no constraint (a number there is the VNAV prediction). Do not guess colours from other Garmins. → [citation680.md](../citation680.md)

## C680-9

- State (measured in flight 2026-09-15): `touch-button-set-value` is a CHOICE and a `touch-button-toggle` whose text is a state word (On / Off / Normal / Auto / Standby) behaves as one — both read ", selected" when `toggle-status-bar-on`, nothing otherwise; only a real toggle reads ", on" / ", off". Never render "On, on".
- A group title is ONLY a `<label>` or a class ending in `title`, placed BEFORE the group's first button. "-label" classes are value captions (Landing Data's "Landing Weight" after its buttons, Weight and Fuel's `wf-label-value-row`) and named unrelated buttons when they were accepted.
- The "first button names the rest" rule applies only to a button that is a bare value or a generic word (`BARE_VALUE`: "117 KT", "1000 NM", "Settings") — MFD Home lays out its directory buttons four to a row, and "Map Settings: TAWS" was the result without that gate. `press(label)` matches the spoken label first, then the button's own text. → [citation680.md](../citation680.md)

## C680-10

- Marks left on page elements (`__msfsbaGroupTitle`, `__msfsbaPair`, and `__msfsbaLayer`, the top popup's number the window resets its cursor on) are stamped from a RANDOM start per install: they outlive a re-installed agent, and counting from 1 again collides with the old marks and hides content.
- EFB `scrapeId` starts at a RANDOM value per install. Ownership marks are expando properties on page elements and survive a re-install; counting from 0 made read N of a new install match read N of the old one, and the whole Payload weight table vanished. → [citation680.md](../citation680.md)

## C680-11

- Checklists has its own reader over ONE `.cl-checklist-group`; never run the whole-page walk there (every category is pre-rendered: Abnormal ~9,800 elements, Emergency ~9,300). A read costs ~20 ms.
- Reading order is by column: a container whose children include two tall blocks side by side is a column container (absolutely placed children count only at >= 180 x 150 px, so the Access door panels stay spatial); the key is the column's LEFT EDGE, not its DOM index.
- Icon-only buttons are named from `data-tip` / `title` / `aria-label`. A paragraph with inline highlights is read whole, in markup order.
- A control's idx is stamped on its DOM element once (from a random start per install, C680-10) and `clickElement` / `setValue` look the element up by it in the latest read: a press made against an older read reaches the same control, or answers "none" when it has gone, never whatever now sits at that position (a removed cover's alert shifts every line below it). The old window pressed by list position and spoke the result itself (`C680EfbRows`, retired 2026-12-03 with the move to the shared tablet window).
- A greyed-out control is read as dimmed and refused ("disabled"), never pressed: the vendor's `_applyGroundOpsState` sets `disabled` on the service-card and Access switches (their card gets `ground-service-disabled` / `access-panel-disabled`) and on the O2/N2, hydraulic, water and lavatory buttons whenever the aircraft is airborne or above 2 kt, and pointer-events:none on the battery terminals. The old window read none of this, so a press on a greyed-out card seemed to work and did nothing.
- Checklist text comes from `textContent`, severity from `cl-cas-{warning,caution,advisory}` with `-pfd` and `-clr` variants. → [citation680.md](../citation680.md)

## C680-12

- **Output D (destination distance)**: the G3000 publishes none — `GPS FLIGHT PLAN TOTAL DISTANCE` reads 0 and the stock GPS waypoint list is empty (measured in flight). `coherent-c680-mfd-agent.js` `dest()` reads the live FMS on the MFD view (`wtg3000-mfd` element → `.fms` → `getPrimaryFlightPlan()`): last leg's `calculated.cumulativeDistanceWithTransitions` minus the active leg's (METRES), plus `GPS WP DISTANCE`. The time is `GPS ETE`, which does track the destination. `C680Destination.Compose` builds the sentence and never invents a distance. → [citation680.md](../citation680.md)

## C680-13

- **MFD agent (synoptics and strip) rules**: the synoptic diagrams are unclassed SVG tspans, so they are read by GROUP ID (`L-GEN-OUTPUT`, `L-AVN-BUS`, `LEFT-BOOST-PUMP`, `FUEL-TRANSFER-VALVE`, `Frame 6`…) and colour (green `#00BF4A` = powered / running / open, white = off / closed; a valve's one visible line is green when open). Only the two engine generators have a GEN OFF box. The checklist pane is `.checklist-pane-item`. In the strip, HYDRAULICS values are spans with children and ELECTRICAL labels sit between their left and right values: both are read by class, not position. → [citation680.md](../citation680.md)

## C680-14

- **CAS**: a monitor over the pilot PFD's list speaks each posted and cleared message with its severity ("Caution: FUEL IMBALANCE", "Advisory cleared: NO TAKEOFF"). Baseline-first (a reconnect never re-reads the list), queued, Ctrl+E toggles it, and Ctrl+M carries one row per severity (CAS Warnings / Cautions / Advisories / Status Messages). Master warning and caution speak on change from the stock lamps. → [citation680.md](../citation680.md)

## C680-15

- Cabin animation toys (seat swivels, armrests, tables, galley and lavatory drawers, window shades, sunvisors, curtains, storage doors, the novelty clickspots): plain L:var toggles no pilot needs.
- Pictures: the navigation and traffic maps, weather radar, charts, the PFD tapes and rose.
- The PAX cabin display; the stock MSFS 2024 EFB (the aircraft's own EFB is in scope).
- Copilot duplicates of yoke buttons that share one variable; camera and view clickspots.
- Not settable by event on this avionics, measured: the autopilot bank limit, the IAS/Mach units, the transponder mode (the touchscreen pages own them); the ADF frequency entry (BCD layout unverified); the next-waypoint ident (a string SimVar the app cannot register).
- The autopilot BANK button: on the ground neither `AP_MAX_BANK_SET`, `AP_MAX_BANK_INC` nor the button's own input event moved the bank limit (2026-09-27). To be measured airborne before it is offered.
- The display reversion "buttons": lamp-only variables with no clickable and no reader.
- The standby instrument's EFB settings. Its configured speed and altitude limits read 0 unless the EFB sets them, so no limits row is shown. → [citation680.md](../citation680.md)

## C680-16

- Verify a write by reading it back through a Coherent view, not the SimConnect MCP's calculator results: after K-events the MCP's reads came back stale or garbage (the pitch trim read 0 % while Coherent showed 100 %), and its execute mode silently drops writes.
- Names come from the package XML (`docs/citation680-variables.md` has the one-liner); values are read through a Coherent view or SimConnect data definitions — never through the MCP's MobiFlight list, which GSX crowds out, and never through a long run of MCP calculator reads, whose per-client registration cap makes every new expression return 0 mid-session.
- `tools/c680-gen/gen-breakers.js` regenerates `C680BreakerTable.cs`; `tools/c680-gen/enumerate-controls.js` prints every interaction node the model declares, and `C680InteractionSurfaceTests` checks that each is either a control or a named omission. → [citation680.md](../citation680.md)

## C680-17

- **Walking the touchscreens in flight** (2026-09-15, owner-authorised): never press a choice button (`touch-button-set-value`, state-word toggles), a pane selector (Map / Traffic / Weather, the synoptics), a test (Engine Fire, Smoke Detect, Overspeed, HF1/HF2), or Nav Source / Bearing; revert a relabelled button by its POSITION, not its label; never press inside a popup (most are selection lists). The first attempt broke each of these rules once. Nav Source on PFD Home CYCLES the autopilot's lateral source on every press. → [citation680.md](../citation680.md)

## C680-18

- **The electrical rows differ by simulator, in ONE mapping.** MSFS 2020 refuses `LINE CONNECTION ON`, `ELECTRICAL GENERATOR VOLTAGE` and `ELECTRICAL GENERATOR AMPS` (NAME_UNRECOGNIZED, measured 2026-12-03, package 1.0.7), and on MSFS 2024 the stock alternator and main-bus SimVars do not move (measured 2026-09-09). So `C680ElectricalSources` says which variable key each Electrical and APU status row reads in each simulator; `GetPanelDisplayVariables` shows only the running simulator's keys (Unknown reads as 2024, the PR's rows unchanged). Every key of both columns is registered in either simulator. Every 2020-only key is an on-request readout on its own data definition, never in the shared batch, where a name the other simulator refuses would shift every later value ([VAR-7]); the 2024 External Power row is batch-excluded for that reason, and the other 2024 line and generator rows are on-request already. MainForm's display-list cache keys on the simulator too, because a panel can be built before the simulator is known. The definition reads the simulator through `AttachSimSource`, which `SwitchAircraft` calls as soon as the C680 is the current aircraft: with the source set only in `Start()`, near the end of the switch, the re-registration's DoEvents pump delivered SimVar events that built the cache from no source (the 2024 rows) under the key FS2020, and it was never rebuilt (found 2026-12-04, a switch from the Fenix on 2020). The one per-simulator value outside those rows, the AUX HYD PUMP's circuit, lives there too (`AuxHydPumpCircuit`). Never put a per-simulator name anywhere else, and never show a 2020 source on 2024 or the reverse: each reads a plausible but wrong value in the other simulator (a 0 on 2024's mirrors and buses). → [citation680-variables.md](../citation680-variables.md)

## C680-19

- **The FMA rides the one MFD client, continuously.** The G3000 autopilot runs on the MFD view (WT's `G3000Autopilot` inside `WTG3000MfdInstrument`), and its `fmaData` is what the PFD's FMA draws, so the FMA is read there: `wtg3000-mfd` → `.fsInstrument.autopilot.fmaData.get()`, plus the bus cache's `g3000_at_fma_data`, `vnav_path_mode` and `cws_active` (never published = false), measured on the ground 2026-12-05 (MSFS 2020). The definition's `MfdClient` is therefore created by `Start` beside the CAS monitor and stays ACTIVE: its loop calls the agent's `scrape()` (now the FMA) every 250 ms and reconnects by itself after a drop or a panel reload; the engine strip (`eis()`), the panes and the destination are read on demand over the same socket. Never make it lazy or inactive again (the FMA would go silent until Alt+E), and never open a second MFD socket (DBG-9). Side effect: while BA flies the C680, `tools/coherent-eval.ps1` cannot attach to the MFD. The loop survives a socket the sim dropped because `CoherentDisplayClient` stops only on `CoherentConnectionHealth.IsShutdown` (COH-1, fixed for this client 2026-12-05); a monitor created after the client takes the rows it already holds (`CurrentRows`), since the client pushes again only on a change. → [citation680.md](../citation680.md)

## C680-20

- **The announcer** (`C680FmaMonitor` over `C680FmaAnnouncer`) compares what the pilot would hear (`C680FmaReading`), never the raw modes; the first reading, a reading after the FMA was unreadable and the first reading of a new agent session (every install draws a random session id, so a reconnect or a reload re-baselines) are silent; a change speaks once it has held 300 ms, so changes that land together are one line. Non-interrupting announce, Ctrl+M row "FMA Changes". AP, YD and the autothrottle's on/off are their own rows and never in the FMA line.
- **Names** come from the page's own enums (`msfssdk.APLateralModes` …, reverse-mapped), never a C# copy of their numbers. Only the PFD's abbreviations (GPSS FMS, ROLL ROL, LEVEL LVL, HEADING HDG, PITCH PIT, and the vendor's CWS directors 898 PIT / 899 ROL) are a table, `C680FmaText.Abbreviation`, because the mapping exists only as methods of the PFD's FMA component in a module closure no global reaches (a search of the PFD instrument's object graph found none). → [citation680.md](../citation680.md)

## C680-21

- **On MSFS 2020 the input events do nothing from outside the model.** The 2020 cockpit's own clicks use the same `B:` input events as 2024 (`B:ENGINE_Starter_n_Toggle`, `B:ELECTRICAL_APU_Generator_1_Set` …), but they act only inside the model's behaviour context: sent from MobiFlight's calculator, each was ignored (measured 2026-12-05, package 1.0.7, each old form tried once: STBY PWR, both starters, RUN/STOP, GEN L/R, APU GEN, STARTER DISENG). So `C680Commands.For` sends on 2020 what each input event's own code runs, each measured to act: the STBY battery template's code plus its position var; `n 1|0 (>K:2:ALTERNATOR_SET)` and `3 1|0 (>K:2:APU_GENERATOR_SWITCH_SET)` (SET, never the cockpit's OFF toggle, which would turn an off generator on); a starter's `K:TOGGLE_STARTERn` only while it is off; RUN/STOP's `MIXTUREn_SET` and `TURBINE_IGNITION_SWITCH_SETn`, absolute and never gated on the mixture (which stays 100 at Stop on 2020); STARTER DISENG the template's guarded toggles. MSFS 2024 keeps its measured `B:` forms; whether the K: forms act on 2024 is not measured. Each goes through the unique path ([VAR-4]: a repeat is identical text).
- **State per simulator.** A control whose state is read from a different variable on each simulator is a pair of keys in `C680ElectricalSources.Switches` (RUN/STOP, GEN L/R, APU GEN), both in the panel's control list; `IsPanelControlVisible` shows the running simulator's one (Unknown as 2024, as [C680-18]), the other's updates are swallowed silently, and Ctrl+M lists only the running simulator's. RUN/STOP on 2020 reads the plugin's run input `L:SW_SOV_ENGINE_RUN:n`. No GEN or APU GEN switch position is readable on 2020 (the plugin keeps it in a JS subject, its `L:SW_SOV_*_GEN_SWITCH` publish read 0 on line, and `B:` reads answer nothing, so `C680SwitchMirror`'s copies read 0): the 2020 control reads the bus-connection mirror, says "On line" / "Off line" and is named "… GEN Switch, line state"; never show a switch position there. A pick is read again two seconds later, because the aircraft may keep the line as it was. Each 2020 control streams on its own subscription, off the shared batch. → [citation680.md](../citation680.md)

## C680-22

- **The C680 builds on the shared base variables.** Until 2026-12-05 `SkywardC680Definition.BuildVariables` built from its own panels only, the one aircraft that never called `GetBaseVariables()`, so the pitch-trim call-out (`MON_ElevatorTrim`), the "Airborne" / "On ground" call-out and every feature reading `SIM_ON_GROUND`'s edges (touchdown and liftoff handling, the ground-speed call-outs' on-ground gate, the 1,000-foot call-outs), `GROUND_VELOCITY`, `G_FORCE`, the touchdown rate, the glideslope alive / lost call-out and hand fly's pitch and bank feed (`GetVariableDataDefinition("PLANE_PITCH_DEGREES")` answered -1) were dead on it. Trimming was silent. Never drop the call again.
- **One key per quantity.** A C680 row that reads a base variable's SimVar uses the base key: the Gear and Brakes panel's ground row is `SIM_ON_GROUND` ("Ground State"); the old `C680_ON_GROUND` (a cached, batched second `SIM ON GROUND`) is gone, as two continuous batched copies of one name shift every later slot (VAR-7, `VarNameCollisionTests`). The C680's own "Pitch Trim" row reads `ELEVATOR TRIM PCT` (percent, what the typed entry takes) and is a different name, so it stays.
- **Trim wording.** The shared default, "Trim up 0.3" in tenths of a degree: the EIS STAB readout shows `ELEVATOR TRIM POSITION` in degrees to a tenth, nose up as minus (5 % read "-0.3", 2026-12-05), so the number is the display's and the word replaces its sign. A typed pitch trim (percent) is confirmed once, also with trim announcements off (CORE-7), by `NoteTypedPitchTrim`: "Pitch trim set to 5 percent, trim up 0.3"; it tells the call-out (`NoteElevatorTrimAnnounced`), so the stabiliser's travel and arrival are not spoken again. → [citation680.md](../citation680.md)

## C680-23

- **The handle only.** The cockpit click writes only `L:SW_SOV_PARKING_BRAKE` (`SOV_Logic.xml`, `LANDING_GEAR_Switch_ParkingBrake`), and the plugin (`SovereignMfdPlugins.js`, package 1.0.7, read 2026-12-05) turns the stock `PARKING_BRAKES` / `PARKING_BRAKE_SET` events into the same L:var, so BA's PARK BRAKE writes that L:var and nothing else, on both simulators. Whether the brakes then hold is the aircraft's: in realistic mode (`L:SW_SOV_REALISTIC_PB` = 1, default) they latch only with the handle on AND both toe brakes over 2000 psi (toe psi = pedal x pressure / 3000 x pressure, so from about 2450 psi system pressure: an engine or the AUX pump, never the APU); in simplified mode above 2400 psi. The plugin then sets the stock `BRAKE PARKING POSITION`, the "Parking Brake Holding" row (also set by chocks).
- **No BA feedback of its own.** When the handle is set and the brakes do not hold, the aircraft posts the CAS caution PARK BRAKE LOW PRESS, which the CAS monitor speaks (confirmed live by the owner, 2026-12-05). A 757-style set with full braking and a spoken result (86821778b) was reverted at the owner's decision: BA never does more than the cockpit control does, and the pilot holds the brakes with pedals or the sim's brake key. → [citation680.md](../citation680.md)
