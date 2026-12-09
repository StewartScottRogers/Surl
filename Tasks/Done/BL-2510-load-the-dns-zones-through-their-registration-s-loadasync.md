---
id: BL-2510
title: Load the DNS zones through their registration's LoadAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2503, BL-2500]
touches: [Application/Surl.Composition.UnitLibrary/DnsZoneStoreRegistration.cs, Application/Surl.Composition.UnitTests/DnsZoneStoreLoadTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2510 — Load the DNS zones through their registration's LoadAsync

## Goal

`DnsZoneStoreRegistration.LoadAsync` loads the DNS zones from `<data directory>/.surl/dns/*.zone` through an
`IStoreFolder`, with the same zones and failure text as `SurlServerComposition.LoadDnsZonesAsync`.

## Context

Part of BL-2472's split (coordinator request 2026-12-09). ADR-0200 decision 2 (folder name `dns` for the store
`zones`), ADR-0092 decision 1 and decision 6 (zones read once; a reset writes no file). Today's loader is
`LoadDnsZonesAsync` over `ComposeDnsZoneFolder` in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`;
read and call it or its helpers, do not edit that file. The registration's operations are BL-2503's (this task
follows it in the same file); the folder is BL-2500's `ContentFileSystemStoreFolder`.

`LoadAsync` builds the `DnsZoneSet` from the folder; a registration built over an existing set (as `ComposeStores`
builds it today) keeps working. Zones that are registered but not held (no `dns` URL) still load, as today. Without
`--directory` there is no zone. The start still calls the old loader: BL-2473 switches it. A malformed zone file
throws `StoreLoadException` whose `Reason` is exactly the old `(37)` text's reason.

## Acceptance criteria

- [x] A test over an in-memory `IContentFileSystem` holding two `.surl/dns/*.zone` files shows `LoadAsync` reads the files the old loader reads and yields the same zones (compared as `ReadZone` text), and a non-durable folder yields none.
- [x] A test with a malformed zone file shows `StoreLoadException` with the old loader's `<file>` and `<reason>`.
- [x] `DnsZoneStoreTests` and `DnsZoneStoreOperationsTests` pass unchanged.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk formats and messages are unchanged.
- Stand-in: the zones persist through the seam a custom store uses.
- `touches` is narrowed to two files so the five loads run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. DnsZoneStoreRegistration loads the DNS zones from its dns folder through LoadAsync over IStoreFolder
