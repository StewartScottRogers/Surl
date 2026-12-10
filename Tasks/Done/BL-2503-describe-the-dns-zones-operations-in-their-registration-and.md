---
id: BL-2503
title: Describe the DNS zones' operations in their registration and forward ComposedStores' zone members to it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Zones.cs, Application/Surl.Composition.UnitLibrary/DnsZoneStoreRegistration.cs, Application/Surl.Composition.UnitTests/DnsZoneStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2503 — Describe the DNS zones' operations in their registration and forward ComposedStores' zone members to it

## Goal

The DNS zone registration describes its seed, read and list operations as data (`add_zone`, `read_zone`,
`list_zones`), and `ComposedStores`' zone members are one-line forwards to it.

## Context

Part of BL-2483's split (coordinator request 2026-12-09). ADR-0200 decision 5, ADR-0158 and its Amendment 1,
ADR-0164 decision 9. Sources: both `SeedZoneAsync` overloads, `ListZoneApexes` and `ReadZone` in
`Application/Surl.Composition.UnitLibrary/ComposedStores.Zones.cs` (BL-2498 put them there); target
`DnsZoneStoreRegistration.cs`. Arguments are the typed member's parameters in snake_case; `keepOnReset` is the
`Flag` argument `keep_on_reset`. Zones not held because no `dns` listen URL serves them keep today's answers (an
empty list, `NotFound`, `InvalidOperationException` for a seed).

The `dnsZones` field stays in `ComposedStores.cs` until BL-2484. The typed members keep their signatures.
`SurlServerComposition.Start.cs` builds the list as `ISurlStore`s after BL-2469, so it needs no edit. Loading the
zones through `LoadAsync` is BL-2510's, which edits the same registration file after this task.

## Acceptance criteria

- [x] `DnsZoneStoreRegistration.Operations` describes `add_zone`, `read_zone` and `list_zones` with ADR-0200's kinds and arguments, and each zone member in `ComposedStores.Zones.cs` is a one-line forward.
- [x] `DnsZoneStoreTests`, `ComposedStoresZoneReadTests` and `ServedStoresTests` pass unchanged.
- [x] `DnsZoneStoreOperationsTests` run each operation through `ComposedStores.RunOperationAsync` (BL-2478) and show the same result, `Seeded` event and refusals as the typed member, `keep_on_reset` surviving a reset included.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a test seeds DNS through the same generic call as any new store.
- `touches` is narrowed to three files so the store moves run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. DNS zones describe add_zone, read_zone and list_zones in their registration; ComposedStores' zone members forward to it
