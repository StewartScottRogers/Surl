---
id: BL-2463
title: Take the control endpoint's store names from the stores the instance registers
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2462]
touches: [Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Composition.UnitLibrary/ComposedControlTarget.cs, Application/Surl.Composition.UnitTests/ComposedControlTargetTests.cs, Application/Surl.Composition.UnitTests/ComposedControlTargetStoreNamesTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2463 — Take the control endpoint's store names from the stores the instance registers

## Goal

The control endpoint's `store` event filter and `stores` query key accept any name ADR-0200 says is allowed
(the well-known names plus the stores the instance registers), read as `StoreName`, and `Surl.Control.UnitLibrary`
no longer enumerates `StoreKind`.

## Context

ADR-0200 decisions 1 and 4, ADR-0164 decision 8, ADR-0195 decision 8. Today `ControlStoreNames`
(`Application/Surl.Control.UnitLibrary/ControlStoreNames.cs`) builds its allowed list from
`Enum.GetValues<StoreKind>()`. `ControlEventQuery.Store` is `StoreKind?`, `ControlEventRequests.StoreOf` reads it,
and `IControlTarget.ResetAsync`, `SnapshotAsync` and `RestoreAsync` take `IReadOnlyCollection<StoreKind>?`.

Give `IControlTarget` the member ADR-0200 names for the instance's known store names. Make `ControlStoreNames` read
from it and change the three members to `IReadOnlyCollection<StoreName>?`. `ComposedControlTarget`
(`Application/Surl.Composition.UnitLibrary/ComposedControlTarget.cs`) implements the interface, so the two
Composition projects change with it, as BL-2287 did. `FakeControlTarget` in the tests changes too.

The refusal text `query key stores must name one or more of <names in ordinal order>, separated by commas` and the
event filter's refusal stay byte-identical for an instance holding only built-in stores. Update
`Application/Surl.Control.UnitLibrary/CLAUDE.md` where it describes these names.

## Acceptance criteria

- [x] `grep -rn "StoreKind" Application/Surl.Control.UnitLibrary --include=*.cs` finds nothing.
- [x] The existing `ControlStoreRequestsTests` and event-filter tests pass with their expected bytes unchanged.
- [x] A new test in `Surl.Control.UnitTests` shows a target holding a store named `calendar` accepts `stores=calendar` and `GET /v1/events?store=calendar`, and lists `calendar` among the allowed names in the `400` for `stores=nope`.
- [x] A test in `Surl.Composition.UnitTests` shows `ComposedControlTarget` reports exactly the instance's registered store names.
- [x] `dotnet build -warnaserror` is clean for both libraries and the whole solution builds.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for both libraries, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: a test-control surface. No protocol server's bytes change.
- Stand-in: a non-.NET suite can reset and filter events of a custom store by name.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decisions 1 and 4 (BL-2460): the `IControlTarget` member is `IReadOnlyList<StoreName> StoreNames`, the stores the instance holds (registered and held); the allowed `store` and `stores` names are those, and the `StoreKind` bridge overloads go in BL-2466.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): the Composition part of touches narrowed to `ComposedControlTarget.cs`, `ComposedControlTargetTests.cs` and a new `ComposedControlTargetStoreNamesTests.cs` (put the new Composition test there), so this runs beside BL-2469 and the other Composition tasks. The dependency on BL-2462 stays: `ComposedControlTarget` passes the `StoreName` sets to the `StoreName` overloads BL-2462 adds and reads `RegisteredStoreOrder` as `StoreName`s; without them it would need a throwaway `StoreName` to `StoreKind` mapping. Leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` to BL-2495.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Control endpoint store names come from IControlTarget.StoreNames (StoreName), custom stores accepted; StoreKind gone from Surl.Control.UnitLibrary
