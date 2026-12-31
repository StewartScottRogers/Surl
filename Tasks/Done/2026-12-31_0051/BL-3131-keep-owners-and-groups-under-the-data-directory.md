---
id: BL-3131
title: Keep owners and groups under the data directory
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3111]
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Stores.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Start.cs, Application/Surl.Composition.UnitTests/OwnerPersistenceCompositionTests.cs, Application/Surl.Composition.Stores.UnitLibrary/ContentStoreRegistration.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3131 — Keep owners and groups under the data directory

## Goal

With `--directory`, owners and groups survive a restart, in `<data directory>/.surl/owners`.

## Context

ADR-0241 decision 2. BL-3111 keeps the records in memory. Load at start as `ObjectMetadataIndex` is loaded in `Surl.Composition`; pin the file's bytes in the format type's remarks.

## Acceptance criteria

- [x] A record written by one content store is read by the next one over the same folder.
- [x] The file is rewritten through a temporary file and `MoveFileReplacing`; a malformed file stops the start with the same exit code as a malformed object metadata index.
- [x] Without `--directory` nothing is written.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

- ContentStore.LoadAndPersistOwnersAsync turns writing on; bytes pinned in OwnerRecordsFormat. A failed rewrite keeps the change and is retried at save.
- SurlServerComposition.UnderTheLock.cs (beyond touches) loads the file under the data-directory lock; owners is now a reserved store folder name (StoreFolderNames.cs).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-31: Doing -> Done. With --directory, owners and groups survive a restart in <data directory>/.surl/owners
