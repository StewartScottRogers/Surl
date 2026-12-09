---
id: BL-2485
title: Serve every registered store's operations on the control endpoint
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2463, BL-2478]
touches: [Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Composition.UnitLibrary/ComposedControlTarget.cs, Application/Surl.Composition.UnitTests/ComposedControlTargetStoreOperationsTests.cs]
requirement: FR-065
created: 2026-12-09
completed: 2026-12-09
---
# BL-2485 — Serve every registered store's operations on the control endpoint

## Goal

A test suite not written in .NET lists the instance's stores and their operations, and runs any operation on any
registered store, through the generic control routes ADR-0200 names. Every existing route answers byte for byte as
before.

## Context

ADR-0200 decision 5, ADR-0124 decision 7, ADR-0164 decision 7. Routes live in
`Application/Surl.Control.UnitLibrary/ControlEndpoint.cs`, `ControlStoreRequests.cs` and `ControlReadRequests.cs`.
Errors go through `ControlError`, `ControlRefusalKind` and `ControlRefusalException`. Add `IControlTarget` members
for describing and running operations. `ComposedControlTarget` (`Application/Surl.Composition.UnitLibrary`)
implements them over BL-2478's `ComposedStores` members, so both library pairs change, as BL-2287 did.

The operation result is written as JSON through a control implementation of the result writer, with snake_case names
and bytes bounded as `ControlShownBytes` does today. ADR-0200 gives the map from refusals to status codes, for
example `400 bad_request` for a bad argument, `404 not_found` for an unknown store or operation, and `409 conflict`
for a store's own refusal. `FakeControlTarget` gains the members. Update `Application/Surl.Control.UnitLibrary/CLAUDE.md`.

## Acceptance criteria

- [x] Tests in `Surl.Control.UnitTests` show the listing route answering every store and operation the target describes, in the JSON ADR-0200 gives.
- [x] Tests show running a seed, a read and a list operation through the generic route passes the arguments to the target and writes its result as ADR-0200's JSON.
- [x] Tests show an unknown store, an unknown operation, a bad argument and a store refusal each answered with ADR-0200's status and error body, with nothing done for the first three.
- [x] A test in `Surl.Composition.UnitTests` shows `ComposedControlTarget` running a test-only store's operation and mapping a `ComposedStores` refusal to the refusal kind ADR-0200 names.
- [x] Every existing control route test passes with expected bytes unchanged.
- [x] `dotnet build -warnaserror` is clean for both libraries, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for both, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies to the routes. The control endpoint's own use of upstream curl is proven by
  `StandInControlEndpointRecipeTests` and is unchanged.
- Stand-in: a Python or Java suite seeds a store Surl added later without a new route.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): `GET /v1/stores` answers `{"stores":[{"store","operations":[{"name","kind","description","arguments":[{"name","type","required","description"}]}]}]}`; `POST /v1/stores/{store}/operations/{operation}` with an optional body `{"arguments":{...}}` answers `{"store","operation","kind","result":{...}}`; refusals `404 not_found` (unknown store or operation, or an invalid name), `400 bad_request` (bad argument or body), `409 conflict` (the store's own refusal). The result is written with `JsonStoreResultWriter`, a `bytes` value as base64.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): the Composition part of touches narrowed to `ComposedControlTarget.cs` and the new test file `ComposedControlTargetStoreOperationsTests.cs` (put the Composition test there, with a test-only `ISurlStore` passed to `ComposedStores`' constructor), so this runs beside the store moves and loads. Dependencies unchanged (BL-2463 for `IControlTarget`'s `StoreName` members, BL-2478 for the generic call; `JsonStoreResultWriter` is BL-2499's, reached through BL-2478). It still serialises with BL-2496 on the `Surl.Control` projects. Leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` to BL-2495; `Application/Surl.Control.UnitLibrary/CLAUDE.md` is updated here as Context says.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. GET /v1/stores and POST /v1/stores/{store}/operations/{operation} serve every registered store's operations
