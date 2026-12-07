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
- [FOC-4] Captain items, never written: throttles and levers, the touchscreens (NAV lights, transponder, radar, FMS, V speeds), external power, takeoff and landing flaps, the brake release, and anything the list leaves "as required" or "as desired", the APU after start among them (owner, 2026-12-07). Full: docs/invariants/first-officer-c680.md#foc-4
- [FOC-5] The yaw damper is switched off only under the "Manage yaw damper" setting and never in the air while the autopilot reads engaged or unread (`C680YawDamperLanding`, the flows' `YawDamperOff`): touchdown is the one backstop that ignores the autopilot. Full: docs/invariants/first-officer-c680.md#foc-5
- [FOC-6] An engine start (`StartEngineKey`) that does not reach 9 percent N2 or a running engine is put back (`AbortStart`: STARTER DISENG, RUN/STOP to Stop), also on the flow's Stop and the window's close; it never leaves a starter turning with no one following it. Full: docs/invariants/first-officer-c680.md#foc-6
