---
paths:
  - "MSFSBlindAssist/Accessibility/GuidanceCuePriority.cs"
  - "MSFSBlindAssist/Accessibility/SpokenLength.cs"
  - "MSFSBlindAssist/Accessibility/ScreenReaderAnnouncer.cs"
  - "MSFSBlindAssist/Services/VisualGuidanceManager.cs"
  - "MSFSBlindAssist/Services/LandingFlareAssistManager.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.Announcements.cs"
  - "MSFSBlindAssist/MainForm.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GuidanceCuePriority*.cs"
---
# Guidance cue priority rules

Loaded when Claude reads matching code. Background: docs/visual-guidance.md, "Cue priority in the flare and rollout". Full text of each rule: docs/invariants/guidance-cues.md.

- [CUE-1] Guidance lines (visual, landing assist, taxi and exit guidance) speak through `ScreenReaderAnnouncer.AnnounceCue`; while a holder keeps the flare/rollout window open, `GuidanceCuePriority` holds other lines while a cue speaks, and a cue cuts a line still speaking, which is said again after: no cue delayed, no line lost. Never gate per source. Full: docs/invariants/guidance-cues.md#cue-1
