---
id: BL-2481
title: Move the message bus's control and operations out of ComposedStores into its own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Bus.cs, Application/Surl.Composition.UnitLibrary/MessageBusStoreRegistration.cs, Application/Surl.Composition.UnitTests/MessageBusStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2481 — Move the message bus's control and operations out of ComposedStores into its own registration

## Goal

The message bus is its own `ISurlStore` registration class holding its reset, snapshot, restore and its seed, read
and list operations described as data. `ComposedStores`' bus members remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0100, ADR-0159, ADR-0164, and ADR-0124's 2026-11-22 amendment (a seed into an
undeclared queue is refused). In `ComposedStores.Bus.cs` (BL-2498 put them there): `BusRegistration()`,
`TakeBusSnapshotAsync`, `SaveBusAsync`, `SeedPublishAsync`, `SeedEnqueueAsync`, `BrowseQueue`,
`ReadRetainedMessage` and `ReadLog`. Move them to a new `MessageBusStoreRegistration.cs` with the operation names
ADR-0200 gives (for example `publish`, `enqueue`, `browse_queue`, `read_retained`, `read_log`). The typed members
keep their signatures and forward. Seeding still saves the bus.

## Acceptance criteria

- [x] `MessageBusStoreRegistration` exists, and every member in `ComposedStores.Bus.cs` is a one-line forward (`BusRegistration()` returns the `MessageBusStoreRegistration`).
- [x] Every existing bus test in `Surl.Composition.UnitTests` passes unchanged.
- [x] A test runs each bus operation through BL-2478's generic call and shows the same result, events and refusals as the typed member, the undeclared-queue refusal included.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: publish over MQTT and consume over AMQP keeps sharing one bus.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `publish`, `enqueue`, `browse_queue`, `read_retained`, `read_log`; arguments are the typed member's parameters in snake_case.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two Composition projects to `ComposedStores.Bus.cs` (BL-2498's partial file), the new `MessageBusStoreRegistration.cs` and the new test file `MessageBusStoreOperationsTests.cs` (put the generic-call tests there), so it runs beside the other store moves. Do not edit `ComposedStores.cs` (the `bus` field stays until BL-2484); leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` to BL-2495. Loading the bus through this class is BL-2508's.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. The message bus is its own ISurlStore registration with publish, enqueue, browse_queue, read_retained and read_log; ComposedStores.Bus.cs only forwards
