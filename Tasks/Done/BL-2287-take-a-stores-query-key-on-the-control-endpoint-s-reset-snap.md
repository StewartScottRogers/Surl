---
id: BL-2287
title: Take a stores query key on the control endpoint's reset, snapshot and restore routes
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2291]
touches: [Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2287 — Take a stores query key on the control endpoint's reset, snapshot and restore routes

## Goal

A test suite not written in .NET names the stores that `POST /v1/reset`, `POST /v1/snapshots` and
`POST /v1/snapshots/{id}/restore` act on.

## Context

ADR-0195 decisions 2, 7 and 8 (control endpoint). The three routes in `ControlEndpoint.cs` gain the query key
`stores`, names separated by commas, spelled as `ControlEventRequests`' `store` filter reads them. Absent is today's
behaviour. An empty value, an empty element or an unknown name is `400 bad_request`, message
`query key stores must name one or more of <the names in ordinal order>, separated by commas`, judged before the
snapshot is looked up. `IControlTarget.ResetAsync`, `SnapshotAsync` and `RestoreAsync` gain
`IReadOnlyCollection<StoreKind>? selectedStores` before the cancellation token (`null`: key absent).

The two `Surl.Composition` projects are touched only because `ComposedControlTarget` implements that interface: it
passes `null` to the existing `ComposedStores` members and a set to BL-2291's, keeping
`ComposedStoreException` as `409 conflict`. The interface change cannot land in one library alone.
`FakeControlTarget` and `TargetWrittenBeforeDeliveredToControlTarget` change with it.

Update the XML docs and `Application/Surl.Control.UnitLibrary/CLAUDE.md` where they describe these routes.

Stand-in: the non-.NET host's control of one store at a time; events and faults are unchanged.

## Acceptance criteria

- [x] Tests in `Surl.Control.UnitTests` show each of the three routes passing the named set to the target, and `null` without the key.
- [x] Tests show `stores=`, `stores=mail,,bus`, `stores=nope` and the key given twice answered `400` with nothing done.
- [x] Tests in `Surl.Composition.UnitTests` show `ComposedControlTarget` resetting `accounts` on a data directory, and an unheld store and a store not in the snapshot as `ControlRefusalKind.Conflict`.
- [x] Existing tests of the three routes without the key pass with their expected bytes unchanged.
- [x] `dotnet build` is clean and the fast tests pass with both libraries at 100% line and branch coverage.

## Notes

- Choices within ADR-0195 (no new ADR): the endpoint passes the named stores each once, in the order first named
  (`ComposedStores` takes them in its own order); names are compared ordinally and untrimmed, so `Mail` and a name
  with a space are `400`.
- The name lookup is the new `ControlStoreNames`, which the event `store` filter now reads too; its refusal's text is
  unchanged.
- No upstream curl measurement applies: a test-control surface, no protocol server's bytes change (ADR-0195 Context).
- Verified 2026-11-29: build with 0 warnings, `dotnet format --verify-no-changes` clean, fast tests 31412 passed,
  0 failed, 3 skipped; `Measure-CodeQuality.ps1` gives both libraries 100% line and branch, 0 failing members.
- Left to their tasks: `--aihelp` and manual text (BL-2288), the pinned upstream curl proof (BL-2289), README, wiki,
  glossary and FR-061 (BL-2290).

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Stores query key on reset, snapshot and restore routes; build clean, fast tests green
