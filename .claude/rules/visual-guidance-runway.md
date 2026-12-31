---
paths:
  - "MSFSBlindAssist/Services/VisualGuidance*.cs"
  - "MSFSBlindAssist/Aircraft/IAircraftDefinition.cs"
  - "tests/MSFSBlindAssist.Tests/**/*VisualGuidanceHoldOff*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*VisualGuidanceRunwayDatum*.cs"
  - "tests/MSFSBlindAssist.Tests/**/*VisualGuidanceTouchdown*.cs"
---
# Visual guidance's landing threshold, glide path angle, wheel height, flare words, tone, hold-off and centreline rules

Loaded when Claude reads matching code. Background: docs/visual-guidance.md, "Where the path starts and how steep it is". Full text of each rule: docs/invariants/visual-guidance-runway.md.

- [VG-30] Visual guidance measures every distance, along-track position and path height from the painted landing threshold (`VisualGuidanceThreshold.Of`: the runway end moved its displaced-threshold offset down the course, an offset reaching the far end ignored), never the runway end's own position: KJFK 22R's 3,471 ft put the path 180 ft low. Full: docs/invariants/visual-guidance-runway.md#vg-30
- [VG-31] The glide path's angle is `VisualGuidanceVertical.PathAngleDeg`: the ILS glideslope's when believable (2° to 8°), else the PAPI's, else 3°; never let a PAPI override a believable ILS angle (the MSFS 2024 navdata has London City's PAPIs at 3.0 beside its 5.5° ILS). Full: docs/invariants/visual-guidance-runway.md#vg-31
- [VG-32] The flare's wheel height (start, calls, target, F, the correction and warning floors) is above the sim's own ground (`VisualGuidanceFlare.WheelHeightFt`: PLANE ALT ABOVE GROUND less the flare bias); the threshold's navdata elevation only where that ground lies over `GroundTrustFt` from it. The glide path stays on the threshold. Full: docs/invariants/visual-guidance-runway.md#vg-32
- [VG-35] In the flare the way is also spoken: "Nose up" or "Nose down" once the pitch is `FlareNoseCallDeg` off the cue (`VisualGuidanceNoseCallGate`), and "Add power" once the speed is `FlareAddPowerLossKt` under the flare's start with the wheels still up (`VisualGuidanceAddPower`). Never "Hold": the pilot held 7° on that word, climbing. Full: docs/invariants/visual-guidance-runway.md#vg-35
- [VG-36] In the flare one tone plays the pitch error on the flare's own scale (`VisualGuidanceOneTone.FlarePitchRangeDeg`: the tuning's `FlareTonePitchRangeDeg`, 3°, never wider than the profile's): on the C680's 10° scale a 1° to 3° error could not be told apart. Full: docs/invariants/visual-guidance-runway.md#vg-36
- [VG-37] A profile that `FlareHoldsOff` (the DA40 alone) ends the ramp at the level attitude of the airspeed now, never the ground speed's, and rises above it only as the speed goes (`VisualGuidanceFlare.HoldOffAboveLevelDeg`): asked level flight with the power on, it passed the runway's end. Never for an aircraft the harness has not flown so. Full: docs/invariants/visual-guidance-runway.md#vg-37
- [VG-38] A profile that `UsesTrueVerticalSpeed` (the DA40, whose indicator is 8.3 s behind) flies the path angle, the flare and the record on `UpdateVerticalVelocity`, never on VERTICAL SPEED; the level hold takes it smoothed. Full: docs/invariants/visual-guidance-runway.md#vg-38
- [VG-39] The bank an aircraft needs to fly straight is measured on final (`VisualGuidanceCentrelineHold`: bank flown less the bank the track's turn takes) and added to the precision track; never a term that builds up with the offset, which threw a coarse pilot across the line. Full: docs/invariants/visual-guidance-runway.md#vg-39
- [VG-40] The lateral law compares the TRUE ground track with the runway's true course (`VisualGuidanceManager.RelativeTrackDeg`), never magnetic with magnetic: the sim's variation is not the navdata's, 13 to 19 ft beside the centreline. The magnetic pair only until a true track arrives. Full: docs/invariants/visual-guidance-runway.md#vg-40
