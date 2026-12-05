---
paths:
  - "MSFSBlindAssist/Aircraft/Citation680/**"
  - "MSFSBlindAssist/Forms/Citation680/**"
  - "MSFSBlindAssist/Resources/coherent-c680-*.js"
  - "MSFSBlindAssist/Resources/coherent-gtc-agent.js"
  - "tools/c680-gen/**"
  - "tools/c680-efb-test/*.js"
  - "tests/MSFSBlindAssist.Tests/**/*C680*.cs"
---
# Skyward Citation Sovereign+ (C680) rules

Loaded with the Sovereign+ code and its Coherent agents. Background: docs/citation680.md and docs/citation680-variables.md. Full text of each rule: docs/invariants/citation680.md.

- [C680-1] Every C680 write is built in ONE place, `C680Commands.For(key, value, sim)`, as the calculator strings the cockpit's own click code runs, guard covers included; a guarded control acts only with its cover open. Full: docs/invariants/citation680.md#c680-1
- [C680-2] The vendor plugin intercepts the generator, APU generator, AP disconnect, autothrottle and pitch-trim stock events: on 2024 drive generators by their own inputs (`B:ELECTRICAL_Alternator_n_*`, `B:ELECTRICAL_APU_Generator_1_Set`; 2020 [C680-21]) and read `LINE CONNECTION ON:n` (2024) or the vendor's bus-connection mirrors (2020) for on line. Full: docs/invariants/citation680.md#c680-2
- [C680-3] Switch positions a data definition cannot read (a `B:` input value, a named circuit) are copied into `L:MSFSBA_C680_*` by `C680SwitchMirror`, one calculator string per continuous-batch cycle. Full: docs/invariants/citation680.md#c680-3
- [C680-4] Every display is HTML on the Coherent debugger and each view accepts ONE inspector socket: each window owns its view's client; the definition holds the one MFD client the FMA, the engine strip and the synoptic reader share, and the EFB client the Shift+T tablet window uses. Full: docs/invariants/citation680.md#c680-4
- [C680-5] The G3000 refuses every typed speed target in FMS mode: Ctrl+S, the panel entry and the autopilot window switch the speed source to Manual before setting the target, as pressing the speed knob does. Full: docs/invariants/citation680.md#c680-5
- [C680-6] The GTC agent reads only the layer the pilot can touch: liveness is per `.gtc-view` (skip `hidden`, `occlude-hidden`, close animations, and every view but the topmost live popup); rect checks are useless. Full: docs/invariants/citation680.md#c680-6
- [C680-7] GTC labels and rows are built from TEXT NODES, never leaf elements; adjacent text nodes join with no separator while a `<br>` keeps its space. Full: docs/invariants/citation680.md#c680-7
- [C680-8] A flight-plan leg is ONE row, " (menu)" when it has boxes; its altitude and FPA/speed boxes sit unlisted after every listed button in `A._buttons`, reached by the leg's LABEL (`A.legBoxes`, `A.legBox`, the context menu), never a held index; the altitude display's meaning comes from the WT G3000 v2 source, never guessed colours. Full: docs/invariants/citation680.md#c680-8
- [C680-9] A choice button or a state-word toggle reads ", selected" when `toggle-status-bar-on`, only a real toggle reads ", on"/", off" (never "On, on"); a group title is only a `<label>` or a class ending in `title` before the group's first button. Full: docs/invariants/citation680.md#c680-9
- [C680-10] Marks the GTC and EFB agents leave on page elements (`__msfsbaGroupTitle`, `__msfsbaPair`, `__msfsbaLayer`, `scrapeId`) start from a RANDOM value per install: they outlive a re-installed agent, and counting from 0 or 1 hid content. Full: docs/invariants/citation680.md#c680-10
- [C680-11] The EFB agent reads Checklists through its own reader over ONE `.cl-checklist-group`, never the whole-page walk; reading order is by column LEFT EDGE; icon-only buttons are named from `data-tip`/`title`/`aria-label`; a press finds its control by the idx stamped on it, never by list position; a greyed-out one (`isDisabled`) is refused. Full: docs/invariants/citation680.md#c680-11
- [C680-12] Output D reads the live FMS on the MFD view (`wtg3000-mfd` → `.fms` → `getPrimaryFlightPlan()`), because the G3000 publishes no destination distance; `C680Destination.Compose` never invents a distance. Full: docs/invariants/citation680.md#c680-12
- [C680-13] The synoptic diagrams are unclassed SVG tspans read by GROUP ID and colour (green `#00BF4A` = powered/running/open); the strip's HYDRAULICS and ELECTRICAL values are read by class, never position. Full: docs/invariants/citation680.md#c680-13
- [C680-14] The CAS monitor over the pilot PFD's list is baseline-first (a reconnect never re-reads the list), queued, toggled by Ctrl+E, with one Ctrl+M row per severity. Full: docs/invariants/citation680.md#c680-14
- [C680-15] Deliberate omissions, never added: cabin animation toys, pictures (maps, radar, charts, tapes), the PAX display and stock EFB, copilot yoke duplicates, controls this avionics does not take by event (bank limit, IAS/Mach units, transponder mode, ADF entry), and lamp-only reversion buttons. Full: docs/invariants/citation680.md#c680-15
- [C680-16] Verify a write through a Coherent view, never the SimConnect MCP's calculator reads (stale or garbage after K-events, a per-client registration cap); names come from the package XML; `C680InteractionSurfaceTests` covers every interaction node. Full: docs/invariants/citation680.md#c680-16
- [C680-17] Walking the touchscreens in flight never presses a choice button, a pane selector, a system test, Nav Source or Bearing, or anything inside a popup; revert a relabelled button by its POSITION, not its label. Full: docs/invariants/citation680.md#c680-17
- [C680-18] Which variable each Electrical and APU status row reads per simulator lives ONLY in `C680ElectricalSources`; the panel shows the running sim's keys (Unknown = 2024, the PR's rows), every 2020-only key is an on-request readout off the shared batch, and MainForm's display-list cache keys on the simulator. Full: docs/invariants/citation680.md#c680-18
- [C680-19] The one MFD client (`MfdClient`) starts ACTIVE with the CAS monitor and polls the FMA every 250 ms, reconnecting by itself (COH-1); strip, panes and destination read on demand over it, never a second socket. Full: docs/invariants/citation680.md#c680-19
- [C680-20] `C680FmaAnnouncer` compares the spoken slot texts, never raw modes; the first reading, one after the FMA was unreadable and the first of a new agent session are silent baselines; a change speaks after a 300 ms settle; mode names come from the page's enums, only the PFD abbreviations are a table. Full: docs/invariants/citation680.md#c680-20
- [C680-21] On MSFS 2020 a `B:` input event sent from MobiFlight does nothing: `C680Commands.For` sends the input event's own K:/L: code there (STBY PWR, starters, RUN/STOP, GEN, APU GEN, STARTER DISENG). A control whose source differs by sim is a pair in `C680ElectricalSources.Switches`; a 2020 GEN control shows the line, never a switch position. Full: docs/invariants/citation680.md#c680-21
