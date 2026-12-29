---
paths:
  - "MSFSBlindAssist/Accessibility/GuidanceCuePriority.cs"
  - "MSFSBlindAssist/Accessibility/HeldLine.cs"
  - "MSFSBlindAssist/Accessibility/ScreenReaderAnnouncer.cs"
  - "tests/MSFSBlindAssist.Tests/**/*GuidanceCuePriority*.cs"
---
# Held line rules

Loaded when Claude reads matching code. What becomes of a line the guidance cue gate (CUE-1, `.claude/rules/guidance-cues.md`) holds. Full text of each rule: docs/invariants/held-lines.md.

- [CUE-2] A held line is pruned or merged only by the `HeldLine` its source gives through `ScreenReaderAnnouncer.Announce(string, HeldLine)` (supersede key, passing reading, still-true check, recompose), never by its words; a line with none is always said. The gate prunes before each release; the closing cue never cuts a line released in the window. Full: docs/invariants/held-lines.md#cue-2
