---
id: BL-2478
title: Run any registered store's seed, read and list operations by name in ComposedStores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2471, BL-2477]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2478 — Run any registered store's seed, read and list operations by name in ComposedStores

## Goal

`ComposedStores` lists every registered store's operations and runs one by store name, operation name and argument
values, refusing an unknown store, an unknown operation or bad arguments, so hosts need one generic call.

## Context

ADR-0200 decision 5. Add the two members ADR-0200 names to `ComposedStores`
(`Application/Surl.Composition.UnitLibrary/ComposedStores.cs`, or a new partial file
`ComposedStores.Operations.cs`, since `ComposedStores.cs` is 926 lines): one that describes the operations of each
held store, in registered order, and one that runs an operation. They reach stores through BL-2471's registry.

Built-in stores describe no operations yet: BL-2479 to BL-2483 add them. Test with test-only `ISurlStore`s
registered into the composition. A seed runs without consulting the fault plan. A refusal by the store, for example
a quota, surfaces as the typed result or exception ADR-0200 names, never as a host-specific error.

## Acceptance criteria

- [ ] A test shows the description lists a test-only store's operations with their kinds and arguments.
- [ ] A test runs a test-only `seed` operation and shows the store changed and one `StoreChangedEvent` with change `Seeded` published, with a fault rule configured that the seed does not trip.
- [ ] Tests show an unknown store, an unknown operation and a bad argument each refused with ADR-0200's exception and text, and nothing changed.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: the one call the control endpoint (BL-2485), `Surl.Api` (BL-2486) and start-time seeds (BL-2489) use.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): the members are `IReadOnlyList<StoreDescription> DescribeStores()` and `Task RunOperationAsync(StoreName, string operation, IReadOnlyDictionary<string, StoreArgumentValue>, IStoreResultWriter, CancellationToken)`; refusals are `StoreNotFoundException` (`no store named 'calendar' is held by this instance`, `the store 'calendar' has no operation 'nope'`), `StoreArgumentException` and `StoreOperationRefusedException`.
