---
paths:
  - "MSFSBlindAssist/FirstOfficer/C680/**"
  - "MSFSBlindAssist/Aircraft/Citation680/SkywardC680Definition.FirstOfficer.cs"
  - "tests/MSFSBlindAssist.Tests/FirstOfficer/C680/**"
---
# First Officer rules: Skyward Citation Sovereign+ (C680)

Loaded when Claude reads matching code, on top of first-officer.md. Background: docs/first-officer.md ("Skyward Citation Sovereign+") and docs/citation680.md. Full text of each rule: docs/invariants/first-officer-c680.md.

- [FOC-1] Every C680 First Officer write goes through the definition's own panel write (`C680FoActionExecutor.Apply`), which builds it in `C680Commands` for the running simulator; a key the definition does not have or claim is REFUSED, never written another way. Full: docs/invariants/first-officer-c680.md#foc-1
- [FOC-2] The read-backs are the INSTALLED aircraft's short normal checklists (`C680ChecklistFile.LoadShortNormal`, `C680FoReadback.Build`): a group per checklist, named from its own title, a line linked by its own words (`LineId`). Never transcribe the vendor's text into code; an unlinked line is a Captain line. Full: docs/invariants/first-officer-c680.md#foc-2
- [FOC-3] A C680 phase is built ONCE into its flow and its action group (`C680FoPhase`), its id the short checklist's title (`C680FoReadback.GroupId`); the Captain's own steps are `Captain` lines in their place in the order, never left out. Full: docs/invariants/first-officer-c680.md#foc-3
- [FOC-4] Captain items, never written, grouped at a flow's top or bottom: throttles, flap settings, the parking brake handle, FMS and V speeds, external power, anything "as required". Fixed-value levers and the touchscreen items (`FirstOfficerWriteKeys`) are the First Officer's, never by pressing a touchscreen page (owner, 2026-12-09). Full: docs/invariants/first-officer-c680.md#foc-4
- [FOC-5] The yaw damper is switched off only under the "Manage yaw damper" setting and never in the air while the autopilot reads engaged or unread (`C680YawDamperLanding`, the flows' `YawDamperOff`): touchdown is the one backstop that ignores the autopilot. Full: docs/invariants/first-officer-c680.md#foc-5
- [FOC-6] An engine start is its own rows (starter, N2 wait, RUN, idle wait), each stopping the flow on failure; a starter a flow pressed (`Starters`) is put back by `AbortStart` (STARTER DISENG, RUN/STOP to Stop) only when that same run stops, unless that engine runs; never a finished run's or a tick's. No step hides a sequence. Full: docs/invariants/first-officer-c680.md#foc-6
- [FOC-7] Engine Start switches the aux hydraulic pump on only for a parking brake read released (`C680FoProcedures.AuxPumpForParkBrake`), waits at most `AuxPumpBrakeWaitSeconds` for Held and switches it off; flow-only rows, and a stopped run has the executor switch it off (`C680FoActionExecutor.ReleaseAuxPump`): the pump warns after two minutes. Full: docs/invariants/first-officer-c680.md#foc-7
