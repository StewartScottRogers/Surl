---
id: BL-2478
title: Run any registered store's seed, read and list operations by name in ComposedStores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2469, BL-2477]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Operations.cs, Application/Surl.Composition.UnitLibrary/StoreDescription.cs, Application/Surl.Composition.UnitTests/ComposedStoresOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2478 — Run any registered store's seed, read and list operations by name in ComposedStores

## Goal

`ComposedStores` lists every registered store's operations and runs one by store name, operation name and argument
values, refusing an unknown store, an unknown operation or bad arguments, so hosts need one generic call.

## Context

ADR-0200 decision 5. Add the two members ADR-0200 names to `ComposedStores` in a new partial file
`Application/Surl.Composition.UnitLibrary/ComposedStores.Operations.cs`, and `StoreDescription` in its own file: one
member describes the operations of each held store, in registered order, and one runs an operation. They reach the
stores through `ComposedStores`' own control list, which holds exactly the held stores as `ISurlStore`s in registered
order after BL-2469; BL-2484 later fills that list from the store registry, so these members need no change then.
Do not edit `ComposedStores.cs` or the other partial files.

Built-in stores describe no operations yet: BL-2479 to BL-2481 and BL-2501 to BL-2505 add them. Test with test-only
`ISurlStore`s passed to `ComposedStores`' constructor as additional registrations (an `IReadOnlyList<ISurlStore>`
after BL-2469). A seed runs without consulting the fault plan. A refusal by the store, for example
a quota, surfaces as the typed result or exception ADR-0200 names, never as a host-specific error.

## Acceptance criteria

- [x] A test shows the description lists a test-only store's operations with their kinds and arguments, and leaves out a held store that describes no operation, as `exchanges`, `producers`, `sessions` and `uploads` do (ADR-0200 decision 5; this criterion moved here from BL-2483).
- [x] A test runs a test-only `seed` operation and shows the store changed and one `StoreChangedEvent` with change `Seeded` published, with a fault rule configured that the seed does not trip.
- [x] Tests show an unknown store, an unknown operation and a bad argument each refused with ADR-0200's exception and text, and nothing changed.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the one call the control endpoint (BL-2485), `Surl.Api` (BL-2486) and start-time seeds (BL-2489) use.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): the members are `IReadOnlyList<StoreDescription> DescribeStores()` and `Task RunOperationAsync(StoreName, string operation, IReadOnlyDictionary<string, StoreArgumentValue>, IStoreResultWriter, CancellationToken)`; refusals are `StoreNotFoundException` (`no store named 'calendar' is held by this instance`, `the store 'calendar' has no operation 'nope'`), `StoreArgumentException` and `StoreOperationRefusedException`.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): depends on BL-2469 (the control list and constructor take `ISurlStore`s) and BL-2477 instead of BL-2471, because the members read `ComposedStores`' held stores directly rather than the registry, which only BL-2484 wires into `ComposedStores`. Touches narrowed to the new partial file, `StoreDescription.cs` and the new test file. Gains BL-2483's "the four operation-less stores are not described" check, phrased for any store with no operation. Runs beside BL-2470.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ComposedStores.DescribeStores and RunOperationAsync run any held store's operations by name
