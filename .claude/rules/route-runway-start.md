---
paths:
  - "MSFSBlindAssist/Navigation/RouteRunwayStart.cs"
  - "MSFSBlindAssist/Navigation/UndrivenClearanceStart.cs"
  - "MSFSBlindAssist/Navigation/ClearanceRows.cs"
  - "MSFSBlindAssist/Navigation/TaxiLeadIn.cs"
  - "MSFSBlindAssist/Navigation/OwnTaxiLine.cs"
  - "MSFSBlindAssist/Navigation/RouteStartAnchorLaw.cs"
  - "tests/MSFSBlindAssist.Tests/OwnTaxiLineTests.cs"
  - "tests/MSFSBlindAssist.Tests/RouteStartAnchorLawTests.cs"
  - "MSFSBlindAssist/Services/TaxiGuidanceManager.Routing.cs"
  - "tests/MSFSBlindAssist.Tests/RouteRunwayStartTests.cs"
  - "tests/MSFSBlindAssist.Tests/UndrivenClearanceStartTests.cs"
  - "tests/MSFSBlindAssist.Tests/ClearanceRowsTests.cs"
  - "tests/MSFSBlindAssist.Tests/TaxiLeadInTests.cs"
---
# Route start rules

Loaded when Claude reads matching code. Background: docs/taxi-guidance.md. Full text of each rule: docs/invariants/route-runway-start.md.

- [RTE-37] A plain route loaded or recalculated on a runway starts on its own nodes (`RouteRunwayStart`: cleared taxiway ahead, nearest ahead, nearest behind, one per exit and bank), never an exit whose route comes back onto it nor a beeline at a parallel; a first-row Turn pick keeps that start; never a runway destination or landing-exit route. Full: docs/invariants/route-runway-start.md#rte-37
- [RTE-38] A lead-in is measured to where the route MEETS the first cleared taxiway (`TaxiLeadIn.Extract`: its first segment of that name, else its first node on it), never across the whole route when the router joined that taxiway at a junction. Full: docs/invariants/route-runway-start.md#rte-38
- [RTE-39] A first cleared taxiway the route never drives and turns straight back at (`UndrivenClearanceStart`) is left out and SAID, from a lead-in or a runway start; never the last cleared taxiway, one a Turn pick is keyed to, or one the route only passes through; one kept is said too (`TurnBackNote`). Full: docs/invariants/route-runway-start.md#rte-39
- [RTE-43] A refused lead-in never moves the route start to a far cleared taxiway while a mapped way exists from beside the aircraft (`MappedWayWhenLeadInRejected`). Full: docs/invariants/route-runway-start.md#rte-43
- [RTE-44] With no clearance, a far start ahead of the nose gives way to a nearer node behind (`RouteStartAnchorLaw.NearestReplacesFarAhead`). Full: docs/invariants/route-runway-start.md#rte-44
- [RTE-45] A route start over unmapped ground moves to an end of the taxi line under the aircraft (`OwnTaxiLine.Start`); one reached over mapped pavement stays. Full: docs/invariants/route-runway-start.md#rte-45
