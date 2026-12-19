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

- [CUE-3] The hold never holds the pilot's own keys: hotkey readouts and the bracket keys' echoes speak inside `ScreenReaderAnnouncer.PilotAsked` (through `GuidanceCuePriority.Asked`, at once); the window lets go `GuidanceCuePriority.HoldWithoutCue` (15 s) after its last cue, and exit guidance lets go once stopped on the runway. Full: docs/invariants/cue-hold.md#cue-3
