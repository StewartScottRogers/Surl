---
id: BL-2512
title: Load every store through its registration's LoadAsync at start, saving to disk
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2473]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2512 — Load every store through its registration's LoadAsync at start, saving to disk

## Goal

`StoreLoadWalk` loads each store by calling its registration's `LoadAsync` over its `IStoreFolder`, so a store
registered later (BL-2475) loads at start with no edit to the walk, and the old per-store `Load*Async` loaders are gone.

## Context

- ADR-0200 decision 3: every store loads through its registration, in the order `StoreOrdering.DeriveLoadOrder` derives.
- BL-2506 to BL-2510 gave the content index, mail, bus, LDAP directory and DNS zones a `LoadAsync` over `IStoreFolder`.
  BL-2473 (8190c17b1) built the walk but kept calling the old `Load*Async` loaders. The mail registration's instance
  `LoadAsync` is a no-op, and the static mail and bus loads (BL-2507, BL-2508) copy the folder into an in-memory file
  system, so saves after start would never reach `--directory`. Today the registrations' `LoadAsync` runs only in tests.
- Start in `Application/Surl.Composition.UnitLibrary/StoreLoadWalk.cs`, `MailStoreRegistration.cs`,
  `MessageBusStoreRegistration.cs` and `SurlServerComposition` (`LoadServiceStateAsync`).

## Acceptance criteria

- [x] `StoreLoadWalk` calls each registered store's `LoadAsync`; it names no store type and calls no `Load*Async` loader.
- [x] Mail and the message bus load over the disk file system under `--directory` (or write back), and
      `ServiceStateWalkTests`' test that mail delivered after start lands in `.surl/mail/index` still passes, with a
      matching test for a bus message.
- [x] A file that cannot be read still ends the start with exit 37 and the same text, and a refused mail route with exit 2.
- [x] The `Load*Async` loaders the walk no longer calls, and any member left without a caller, are deleted.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a custom store's own `LoadAsync` runs at start in its derived place, so a test suite's store persists like a built-in one.

- Design: the walk was already calling only `LoadAsync` (on `LoadedServiceStore` entries); the change is what those loads call.
  Each entry's load now calls its registration's own load over the store's `IStoreFolder` (folder names `bus`, `mail`, `ldap`,
  `objects`, `dns`). The mail registration's static load and the bus registration's `LoadAsync` load in place over a
  `ContentFileSystemStoreFolder`'s own file system and path (new internal `FileSystem` and `RootPath`), so they keep saving
  to `--directory`; a non-durable folder reads nothing; any other `IStoreFolder` still goes through the in-memory copy.
  Deleted: `LoadMessageBusAsync`, both `LoadMailStoreAsync`, `LoadLdapServerAsync`, `LoadObjectMetadataIndexAsync`,
  `LoadDnsZonesAsync` and `ComposeMessageBusFiles`, `ComposeMailStoreFiles`, `ComposeLdapDirectoryFile`,
  `ComposeObjectMetadataIndex`, `ComposeDnsZoneFolder`. Their tests moved to `LoadServiceStateAsync` or the registrations' loads.
- Measured: `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-09: Created by the coordinator from BL-2473's report: the walk kept the old loaders because the registrations' loads did not save to disk.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Every start-loaded store loads through its registration's LoadAsync; mail and bus keep saving to --directory; old loaders deleted
