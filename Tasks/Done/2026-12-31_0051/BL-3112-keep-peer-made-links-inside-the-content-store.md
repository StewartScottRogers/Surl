---
id: BL-3112
title: Keep peer-made links inside the content store
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3109, BL-3111]
touches: [Foundation/Surl.Content.UnitLibrary/ContentStore.cs, Foundation/Surl.Content.UnitLibrary/ContentStore.Links.cs, Foundation/Surl.Content.UnitLibrary/ContentExposureOptions.cs, Foundation/Surl.Content.UnitLibrary/ContentStore.Control.cs, Foundation/Surl.Content.UnitLibrary/ContentStoreSnapshot.cs, Foundation/Surl.Content.UnitLibrary/CLAUDE.md, Foundation/Surl.Content.UnitTests/ContentStoreLinksTests.cs, Foundation/Surl.Content.UnitLibrary/ContentDirectoryEntry.cs, Foundation/Surl.Content.UnitLibrary/ContentPathMapping.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChange.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/StoreChangeNameTests.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/SurlEventContractTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3112 — Keep peer-made links inside the content store

## Goal

The content store creates, reads, follows and removes links it keeps itself, only when its exposure options allow.

## Context

Part of BL-3090; ADR-0242 decides. Add the switch to `ContentExposureOptions` (off), and `ContentStore.Links.cs`; path
mapping in `ContentStore.cs` resolves links so every protocol sees them as ADR-0242 says. Follows BL-3111, which also
changes `ContentStore.cs`, `ContentStore.Control.cs` and the snapshot.

## Acceptance criteria

- [x] `ContentStoreLinksTests` creates a link, reads its virtual target and maps a path through it to the target's file.
- [x] A target or a chain that leaves the served root, loops, passes the depth or count limit, or reaches a hidden or forbidden path is answered as ADR-0242 says.
- [x] With the switch off nothing can be created and no kept link is followed.
- [x] Changes publish a `StoreChangedEvent`; reset, snapshot and restore include links as ADR-0242 says.
- [x] No call creates a link on the host file system.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Content.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- ADR-0242 also asks here for `StoreChange.LinkCreated`, `ContentDirectoryEntry.IsPeerLink`, a way to list a directory's links (dangling ones too) for SFTP `READDIR`, `LSTAT`/`READLINK` reads, and `CreateLinkForTheTest`/`ReadLinkForTheTest`.
- Built: `ContentStore.Links.cs`, `ContentLinkResult` (new file, outside `touches`), `LinkCreated`, `ContentStore.LinkClock`; `ReadPeerLinkTarget`, `GetPeerLinkStatus`, `ListPeerLinks` for SFTP.
- A hidden link path answers `NotPermitted` before its directory is looked for, as uploads do (ADR-0031 decision 5), so nothing hidden is revealed.
- Walks that skip peer links are BL-3188; persistence is BL-3187.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The content store makes, reads, follows, lists and removes its own links when AllowPeerLinks is on (ADR-0242)
