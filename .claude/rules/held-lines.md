---
paths:
  - "MSFSBlindAssist/Accessibility/GuidanceCuePriority.cs"
  - "MSFSBlindAssist/Accessibility/HeldLine.cs"
  - "MSFSBlindAssist/Accessibility/ScreenReaderAnnouncer.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GuidanceCuePriority*.cs"
---
# Held line rules

Loaded when Claude reads matching code. What becomes of a line the guidance cue gate (CUE-1, `.claude/rules/guidance-cues.md`) holds. Full text of each rule: docs/invariants/held-lines.md.

- [CUE-2] A held line is pruned only by the `HeldLine` its source gives through `ScreenReaderAnnouncer.Announce(string, HeldLine)` (supersede key, passing reading, still-true check), never by its words; a line with none is always said. `GuidanceCuePriority` prunes before each release, and the closing cue never cuts a line released in the window. Full: docs/invariants/held-lines.md#cue-2
