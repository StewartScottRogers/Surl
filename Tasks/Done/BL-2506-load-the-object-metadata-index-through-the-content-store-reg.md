---
id: BL-2506
title: Load the object metadata index through the content store registration's LoadAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2479, BL-2500]
touches: [Application/Surl.Composition.UnitLibrary/ContentStoreRegistration.cs, Application/Surl.Composition.UnitTests/ContentStoreLoadTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2506 — Load the object metadata index through the content store registration's LoadAsync

## Goal

`ContentStoreRegistration.LoadAsync` loads the content store's object metadata index from
`<data directory>/.surl/objects` through an `IStoreFolder`, with the same contents and failure text as
`SurlServerComposition.LoadObjectMetadataIndexAsync`.

## Context

Part of BL-2472's split (coordinator request 2026-12-09). ADR-0200 decision 2 (`LoadAsync(StoreLoadContext, ...)`,
`StoreLoadException(filePath, reason)`, folder name `objects`), ADR-0072 decision 1, ADR-0031 decision 6. Today's
loader is `LoadObjectMetadataIndexAsync` over `ComposeObjectMetadataIndex` in
`Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`; read and call it or its helpers, do not edit that
file. `ContentStoreRegistration` is BL-2479's; the folder is BL-2500's `ContentFileSystemStoreFolder`.

`LoadAsync` builds what the store holds from the folder; a registration built over an already-loaded index (as
`ComposedStores` builds it today) keeps working. The start still calls the old loader: BL-2473 switches it to the
registry walk. A malformed file throws `StoreLoadException` whose `Reason` is exactly the text the old loader puts
after `Could not read <file>: `. Without `--directory` (`IsDurable` false) the index starts empty, as today.

## Acceptance criteria

- [x] A test over an in-memory `IContentFileSystem` holding `.surl/objects/index` shows `LoadAsync` reads the same file the old loader reads and yields an index equal to the old loader's.
- [x] A test with a malformed index file shows `StoreLoadException` with the old loader's `<file>` and `<reason>` text.
- [x] A test shows a non-durable folder gives an empty index and reads no file.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk formats and messages are unchanged.
- Stand-in: the content store persists through the seam a custom store uses.
- `touches` is narrowed to two files so the five loads run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Added public ObjectMetadataIndex.LoadFromAsync(Stream?) in Surl.Content (the format is internal there) so the registration reads the bytes through the folder; ContentStoreRegistration.LoadAsync(context, fileSystem, servedRoot, events) builds the index. Measured: Composition and Content libraries 0 failing members.
- 2026-12-09: Doing -> Done. ContentStoreRegistration.LoadAsync loads the object metadata index from .surl/objects through an IStoreFolder, same entries and failure text as the old loader
