---
paths:
  - "MSFSBlindAssist/Accessibility/GuidanceCuePriority.cs"
  - "MSFSBlindAssist/Accessibility/ScreenReaderAnnouncer.cs"
  - "MSFSBlindAssist/MainForm.Hotkeys.cs"
  - "MSFSBlindAssist/MainForm.Announcers.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GuidanceCuePriority*.cs"
---
# Cue hold limits

Loaded when Claude reads matching code. What the guidance cue gate (CUE-1, `.claude/rules/guidance-cues.md`) never holds, and when it lets go. Full text of each rule: docs/invariants/cue-hold.md.

- [CUE-3] The pilot's own keys (hotkey readouts, the bracket keys' echoes: `ScreenReaderAnnouncer.PilotAsked`, `GuidanceCuePriority.Asked`) wait for nothing, a cue included, and once cut are never said again. The hold is the flare's only: it ends at touchdown, never on the rollout, and lets go `GuidanceCuePriority.HoldWithoutCue` (15 s) after its last cue. Full: docs/invariants/cue-hold.md#cue-3
