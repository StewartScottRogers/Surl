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
completed:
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

- [ ] Tests in `Surl.Control.UnitTests` show each of the three routes passing the named set to the target, and `null` without the key.
- [ ] Tests show `stores=`, `stores=mail,,bus`, `stores=nope` and the key given twice answered `400` with nothing done.
- [ ] Tests in `Surl.Composition.UnitTests` show `ComposedControlTarget` resetting `accounts` on a data directory, and an unheld store and a store not in the snapshot as `ControlRefusalKind.Conflict`.
- [ ] Existing tests of the three routes without the key pass with their expected bytes unchanged.
- [ ] `dotnet build` is clean and the fast tests pass with both libraries at 100% line and branch coverage.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
