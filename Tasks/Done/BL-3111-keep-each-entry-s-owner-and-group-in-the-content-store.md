---
id: BL-3111
title: Keep each entry's owner and group in the content store
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3108]
touches: [Foundation/Surl.Content.UnitLibrary/ContentStore.cs, Foundation/Surl.Content.UnitLibrary/ContentStore.Ownership.cs, Foundation/Surl.Content.UnitLibrary/ContentStore.Control.cs, Foundation/Surl.Content.UnitLibrary/ContentStoreSnapshot.cs, Foundation/Surl.Content.UnitLibrary/CLAUDE.md, Foundation/Surl.Content.UnitTests/ContentStoreOwnershipTests.cs, Foundation/Surl.Content.UnitLibrary/ContentDirectoryEntry.cs, Foundation/Surl.Content.UnitLibrary/ContentEntryStatus.cs, Foundation/Surl.Content.UnitLibrary/ContentFileStatus.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChange.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreChangeNameTests.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/SurlEventContractTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3111 — Keep each entry's owner and group in the content store

## Goal

The content store keeps an owner and group ID per entry, as its own record and never the host's.

## Context

Part of BL-3090; ADR-0241 decides where they live and what rename, delete, reset and snapshot do. New file
`ContentStore.Ownership.cs`, with the calls in `ContentStore.cs`, reset and snapshot in `ContentStore.Control.cs` and
`ContentStoreSnapshot.cs`. Protocols use it in BL-3114.

## Acceptance criteria

- [x] `ContentStoreOwnershipTests` sets and reads an owner and group, with ADR-0241's default for an entry never set.
- [x] A change publishes a `StoreChangedEvent` with the exchange's ID, and is refused without uploads or for a missing, hidden or read-only-refused path as ADR-0241 says.
- [x] Rename and delete treat the record as ADR-0241 says.
- [x] Reset and snapshot/restore treat it as ADR-0241 says.
- [x] No call reads or changes a host file's owner.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Content.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `SetOwner` (peer) and `SetOwnerForTheTest`; records keyed by request path, in memory only (persisting is ADR-0241's follow-up).
- The new `StoreChange.OwnerChanged` needed two pinning tests in `Surl.Protocol.Abstractions.UnitTests` updated, so they joined `touches`.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The content store keeps each entry's owner and group as its own record
