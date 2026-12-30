---
paths:
  - "MSFSBlindAssist/Services/VisualGuidance*.cs"
  - "MSFSBlindAssist/Services/HandFlyManager.cs"
  - "MSFSBlindAssist/Services/LiftoffHandoffBreadcrumb.cs"
  - "MSFSBlindAssist/Hotkeys/**"
  - "MSFSBlindAssist/MainForm.Hotkeys.cs"
  - "tests/MSFSBlindAssist.Tests/**/*HandFly*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*LiftoffHandoff*.cs"
  - "MSFSBlindAssist/Forms/Settings/HandFlyPanel.cs"
---
# Visual guidance, hand fly and the liftoff handoff rules

Loaded when Claude reads matching code. Background: docs/visual-guidance.md. Full text of each rule: docs/invariants/visual-guidance.md.

- [VG-1] The liftoff cue wording and its mute are one decision in `LiftoffHandoffBreadcrumb.For(...)`; never split them or size a mute by estimate (measure at SAPI `Rate = 0`), and keep every mute under the 3504 ms ceiling by shortening the phrase, never widening the mute (more: see full). Full: docs/invariants/visual-guidance.md#vg-1
- [VG-2] Every path that activates hand fly or visual guidance must leave output hotkey mode first, or the quick-access keys stay dead for the rest of the session; the liftoff auto-handoff calls `hotkeyManager.ExitOutputHotkeyMode()` itself, and that exit must stay silent. Full: docs/invariants/visual-guidance.md#vg-2
- [VG-3] Visual guidance must not require hand fly mode: never reintroduce a `!handFlyManager.IsActive` gate, which produced a confusing three-tone overlap. Full: docs/invariants/visual-guidance.md#vg-3
- [VG-4] Hand fly's tone must auto-mute while VG is active (`SuppressAudio`/`ResumeAudio`): on VG's Hz/pan mapping, it cannot be told from VG's tones. Full: docs/invariants/visual-guidance.md#vg-4
- [VG-5] The quick-access hotkey set must stay reference-counted and shared between hand fly and VG; never split it into per-mode key sets, which caused a double-register conflict. Full: docs/invariants/visual-guidance.md#vg-5
- [VG-7] Always route `cachedBank` through `VisualGuidanceManager.StandardBank()` before any tone or bank-error use: SimConnect's `PLANE_BANK_DEGREES` is left-positive, the tone API right-positive. Full: docs/invariants/visual-guidance.md#vg-7
- [VG-8] `VisualGuidanceManager.Initialize` must stay idempotent by disposing existing tones first (`DisposeTones()`), never by calling `Stop()`, which announces "Visual guidance off" just before "Visual guidance active". Full: docs/invariants/visual-guidance.md#vg-8
- [VG-9] Never re-add a `Start()` call inside `Initialize`: tone start stays deferred to the first `ProcessUpdate`, or a brief fused-tone glitch reappears. Full: docs/invariants/visual-guidance.md#vg-9
- [VG-10] The follower (current) tone must start only if the desired tone started; don't reorder `StartTonesIfNeeded`'s try blocks. Full: docs/invariants/visual-guidance.md#vg-10
- [VG-11] At touchdown VG hands the runway to the rollout cue and stands by (`VisualGuidanceTouchdown`): a bounce is the flare again, silent; go-around power (`IsGoAroundPower`) ends it. Never off on the 1 Hz edge or gated on speed. Full: docs/invariants/visual-guidance.md#vg-11
- [VG-12] Never split VG's lateral and vertical guidance into separate tones: the matching idiom needs one oscillator per role (desired and current). Full: docs/invariants/visual-guidance.md#vg-12
- [VG-13] Desired and current tone waveforms default to different shapes (`VisualGuidanceToneWaveform` triangle, `VisualGuidanceCurrentToneWaveform` sine): identical ones phase-cancel when matched. Full: docs/invariants/visual-guidance.md#vg-13
- [VG-14] Never bake aircraft-specific VG numbers into `VisualGuidanceManager` as consts; they belong on `IAircraftDefinition.GetVisualGuidanceProfile()`. Full: docs/invariants/visual-guidance.md#vg-14
- [VG-15] Never collapse `GlideslopeAltitudeBiasFt` and `FlareAltitudeBiasFt` into one shared constant: they apply in different code paths (glideslope error vs phase detection) and were measured separately. Full: docs/invariants/visual-guidance.md#vg-15
- [VG-18] Visual guidance fails as a missing audible reference, never a wrong steering command: tone work leaves the guidance math alone; a change to the math keeps the sign tests and is measured in the VirtualPilot approach harness against the baseline first. Full: docs/invariants/visual-guidance.md#vg-18
- [VG-19] VG's manual-query grace window may suppress only the bank callouts; phase changes and distance callouts must still fire during a manual readout. Full: docs/invariants/visual-guidance.md#vg-19
- [VG-20] Every rate limit, smoothing filter and derivative in `VisualGuidanceManager` runs on the measured frame time through `VisualGuidanceTiming` (dt capped at 1 s); never a per-update constant: guidance updates every sim frame. Full: docs/invariants/visual-guidance.md#vg-20
- [VG-21] Bank callouts speak only through `VisualGuidanceBankCalloutGate`, at once, the update the phrase changes (the error rounded to a degree; "matched" in at 0.4°, out at 1.0°), interrupting: never a hold, a gap or a wait for a steady bank (the owner, 2026-11-06). Only visual guidance's own lines hold them, for their measured speaking time. Full: docs/invariants/visual-guidance.md#vg-21
- [VG-22] F (`HotkeyAction.ReadTargetFPM`) speaks `VisualGuidanceManager.GetStatusReadout()`: the phase, the sideways position, then the vertical, composed by `VisualGuidanceStatusText`, culture-invariant. Whatever visual guidance speaks on its own in a phase belongs in that phase's readout. Full: docs/invariants/visual-guidance.md#vg-22
- [VG-23] While joining final, visual guidance holds the heading flown (bank 0) until "Turn onto final": when the capture law, clamped to the intercept flown (`VisualGuidanceJoin.TurnCueCrossNm`), first asks 5° of bank, or lined up beside final (`LinedUpBesideFinal`); it never asks a steeper intercept, and Joining never becomes Vectoring by itself. Full: docs/invariants/visual-guidance.md#vg-23
- [VG-24] Above the reference (the path on final, BA's plan while vectoring, the held altitude while joining) means a larger target descent and a lower desired pitch (`VisualGuidanceVertical.TargetDescentDeg`, desired = trim − descent); test-pinned, never flipped. Full: docs/invariants/visual-guidance.md#vg-24
- [VG-25] The desired pitch is the learned trim (`VisualGuidanceTrimLearner`: pitch minus flight path, smoothed) minus the target descent angle (the flare: VG-27); never the vertical-speed derivative or the live AoA, which ran away from the pilot. Full: docs/invariants/visual-guidance.md#vg-25
- [VG-26] Before the flare the vertical cue never asks for a climb, in any phase: below the path, the plan or the joining hold's altitude it asks for level flight (`TargetDescentDeg`'s minimum 0); being low is the pilot's to correct. Full: docs/invariants/visual-guidance.md#vg-26
- [VG-27] The flare's cue ramps, never back, to the flare attitude (`VisualGuidanceFlare.AttitudeDeg`: level attitude + the profile's measured offset, else − the 150 fpm sink's angle), plus `FlareCorrectionGain` × the descent's excess; floating or ballooning it comes down to the recovery sink's attitude (`BalloonCueDeg`). Full: docs/invariants/visual-guidance.md#vg-27
- [VG-28] The capture gain is capped at 90% of the turn rate the profile's largest approach bank gives (`VisualGuidanceJoin.TurnLimitedCaptureGain`); every turn, cue and the pattern's size (`ResizePattern`, until "Turn base") use it at the speed now; only the decision takes it full. Full: docs/invariants/visual-guidance.md#vg-28
- [VG-29] The lateral law steers the ground track to touchdown, crab and all (`VisualGuidanceManager.RelativeTrackDeg`); never the heading low down to decrab: bank turns the path with the nose, and the wind carries the aircraft off the centreline; the decrab is the pilot's. Full: docs/invariants/visual-guidance.md#vg-29
- [VG-33] Before the flare every phase warns by EGPWS envelopes (`VisualGuidanceGroundProximity`), vectoring "Too low" only descending under the plan's floor; a repeat needs 10 s and a fifth (a margin) lower (`VisualGuidanceEnvelopeCall`, `VisualGuidanceTooLowCall`). The flare says only "Sinking" and VG-35's words, no bank numbers. Full: docs/invariants/visual-guidance.md#vg-33
- [VG-34] One tone (the default style) plays the correction, asked less flown (`VisualGuidanceOneTone`): steady on target, beeping faster off it; the follower stays built, silent. Full: docs/invariants/visual-guidance.md#vg-34
