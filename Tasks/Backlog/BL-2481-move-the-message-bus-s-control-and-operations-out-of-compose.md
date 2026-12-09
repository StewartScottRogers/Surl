---
id: BL-2481
title: Move the message bus's control and operations out of ComposedStores into its own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2481 — Move the message bus's control and operations out of ComposedStores into its own registration

## Goal

The message bus is its own `ISurlStore` registration class holding its reset, snapshot, restore and its seed, read
and list operations described as data. `ComposedStores`' bus members remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0100, ADR-0159, ADR-0164, and ADR-0124's 2026-11-22 amendment (a seed into an
undeclared queue is refused). In `ComposedStores.cs`: the inline `StoreKind.Bus` registration,
`TakeBusSnapshotAsync`, `SaveBusAsync`, `SeedPublishAsync`, `SeedEnqueueAsync`, `BrowseQueue`,
`ReadRetainedMessage` and `ReadLog`. Move them to a new `MessageBusStoreRegistration.cs` with the operation names
ADR-0200 gives (for example `publish`, `enqueue`, `browse_queue`, `read_retained`, `read_log`). The typed members
keep their signatures and forward. Seeding still saves the bus.

## Acceptance criteria

- [ ] `MessageBusStoreRegistration` exists, and `ComposedStores` keeps only one-line forwards for the bus members listed above.
- [ ] Every existing bus test in `Surl.Composition.UnitTests` passes unchanged.
- [ ] A test runs each bus operation through BL-2478's generic call and shows the same result, events and refusals as the typed member, the undeclared-queue refusal included.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: publish over MQTT and consume over AMQP keeps sharing one bus.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `publish`, `enqueue`, `browse_queue`, `read_retained`, `read_log`; arguments are the typed member's parameters in snake_case.
