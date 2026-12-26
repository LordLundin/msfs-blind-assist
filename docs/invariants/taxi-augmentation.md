# Online taxi-data augmentation — rules in full

Each section is the complete text of one rule. Its one-line form, under the same ID, is in `.claude/rules/taxi-augmentation.md`, which Claude Code loads when it reads matching code. Background: [taxi-guidance.md](../taxi-guidance.md).
The text is verbatim from CLAUDE.md as of `1f37801a`; a trailing "→ doc" pointer is the original's. Cross-references such as "the bullet below", "above" or "under Core" point at CLAUDE.md's old single list, whose rules now live in several files: search `docs/invariants/` for the rule's key name to find it.

## AUG-1

- Taxi-data augmentation: navdata is AUTHORITATIVE — an existing navdata taxiway/gate name is never overwritten, online names only fill UNNAMED segments, and online-only geometry is IGNORED (never steer on an offset online line). → [taxi-guidance.md](../taxi-guidance.md)

## AUG-2

- Every non-null assignment of `MainForm.airportDataProvider` goes through `MainForm.WithTaxiAugmentation` (pinned by `ProviderWrapGuardTests`): `RefreshDatabaseProvider` once assigned the raw provider, so after any Database Settings visit or database auto-switch the session silently lost online taxiway names, aliases and the route briefing's OpenStreetMap tier. The online-data cache is shared across the switch (online data only, never navdata). The same switch carries the flight plan over with `FlightPlan.CopyFrom` — every property, the SimBrief text and aircraft fields included (`FlightPlanCopyTests`); a field-by-field copy dropped `ExtractedFlightData` and left Describe Route disabled until SimBrief was reloaded. That is a SWITCH (`RefreshDatabaseProvider`); a database BUILD first runs `CloseDatabaseConnections`, which releases the provider through `WithTaxiAugmentation(null)` (so the augmenting decorator goes with it) and drops the flight plan manager, so no plan is carried over a build. → [taxi-guidance.md](../taxi-guidance.md)

## AUG-3

- Taxi-data augmentation is anti-grass: online data NEVER sets a gate Name/position and NEVER adds a selectable gate — gate identity is authoritative from GSX/navdata, online contributes searchable aliases only. → [taxi-guidance.md](../taxi-guidance.md)

## AUG-4

- Do NOT implement OSM `holding_position` hold-short sharpening without an explicit sim-verified ask — augmentation stays NAME-only and must never touch the tuned, safety-critical hold-short placement. → [taxi-guidance.md](../taxi-guidance.md)

## AUG-5

A controller uses a taxiway's current name; a scenery can still have the old one. At WSSS (2026-12-26) the scenery's SC2 is taxiway S, its EP is T, its U3 mostly V10 and its U4 partly V9 and partly V11. "V11, V10, S, T, T13" gave "could not follow specified taxiways": a few pieces the scenery leaves unnamed took the online names S and T (AUG-1), so S counted as a real taxiway and was looked for on those pieces alone, and the alias map gave up on S because it also touched W10 and E6.

`TaxiGraph.ApplyOnlineNames` (TaxiGraph.OnlineNames.cs) gives every named piece the online names it also has, piece by piece, beside its own: `TaxiEdge.OnlineNames`, `TaxiNode.OnlineTaxiwayNames`. `IsOn` and `GetNodesOnTaxiway` answer for both, and everything that follows a clearance asks those. Three limits:

- A name the scenery uses anywhere itself is never an online one: "via B" is the scenery's B (the OMDB collisions the alias map guards against).
- A connected run of such pieces under 100 m counts only where it meets a piece stored under the name. Shorter ones are pieces of crossing taxiways that lay under the online line.
- The stored names never change (AUG-1). `TaxiwayName` on edges and nodes, the taxiway lists, the intersection list and Where Am I read as before.

A route is read back in the clearance's names: `TaxiRouter.NameAsCleared` puts the cleared name on the route's own segment and keeps the scenery's in `SceneryTaxiwayName`, which "Crossing taxiway X" leaves out. A link the clearance did not name keeps the scenery's name. Agreed with the user on 2026-12-26. An alias that stands for one taxiway only and is stored nowhere still resolves to the scenery's name (`ResolveTaxiwayName`), as before.
