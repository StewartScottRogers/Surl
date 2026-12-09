---
id: BL-2500
title: Add the IStoreFolder over IContentFileSystem that roots a store at .surl/<folder>
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2467]
touches: [Application/Surl.Composition.UnitLibrary/ContentFileSystemStoreFolder.cs, Application/Surl.Composition.UnitTests/ContentFileSystemStoreFolderTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2500 — Add the IStoreFolder over IContentFileSystem that roots a store at .surl/<folder>

## Goal

`Surl.Composition` has `ContentFileSystemStoreFolder`, the `IStoreFolder` (BL-2467) over `IContentFileSystem` that a
store loads and saves through, rooted at `<data directory>/.surl/<folder>`, with a read-only form for the `.surl`
folder itself.

## Context

ADR-0200 decision 2 ("Load and save", the path rule, `StateRoot`, `IsDurable`, `Description`). Part of BL-2472's
split (coordinator request 2026-12-09); the five built-in stores' `LoadAsync` (BL-2506 to BL-2510) use it.

- Paths are relative and `/`-separated with no empty, `.` or `..` segment and no root; any other throws
  `ArgumentException`, so a store cannot leave its folder.
- `OpenReadAsync` returns `null` for a missing file; `WriteReplacingAsync` writes under a temporary name, then
  replaces; `DeleteAsync` of a missing file is not an error; `ListAsync` returns the names directly inside, in
  ordinal order.
- `IsDurable` is `false` over a new `InMemoryContentFileSystem` (no `--directory`) and `true` over the
  `DiskContentFileSystem` of `--directory`; `Description` is `<data directory>/.surl/<folder>` for refusal texts.
- The `StateRoot` form is the `.surl` folder itself and read-only: `WriteReplacingAsync` and `DeleteAsync` throw
  `NotSupportedException`.

How today's loaders reach `.surl` is in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`
(`ComposeMessageBusFiles`, `ComposeMailStoreFiles`, `ComposeLdapDirectoryFile`, `ComposeObjectMetadataIndex`,
`ComposeDnsZoneFolder`); read them, do not edit them.

## Acceptance criteria

- [x] `ContentFileSystemStoreFolderTests` over an `InMemoryContentFileSystem` show a write, a read back, a replacing write, a delete, a delete of a missing file, a read of a missing file (`null`) and a listing in ordinal order, all under `.surl/<folder>`.
- [x] Tests show an absolute path, an empty segment, `.` and `..` each refused with `ArgumentException`, and nothing written.
- [x] Tests show the `StateRoot` form reads under `.surl` and refuses `WriteReplacingAsync` and `DeleteAsync` with `NotSupportedException`.
- [x] Tests show `IsDurable` and `Description` for the in-memory and the disk case (the disk case without touching a real disk, through the seam the composition already uses, or by the file system's own durability answer).
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk paths are unchanged.
- Stand-in: a custom store persists under `--directory` through this seam.
- `touches` is narrowed to the two new files (coordinator request 2026-12-09). Do not edit shared test helpers or
  `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. ContentFileSystemStoreFolder, the IStoreFolder over IContentFileSystem rooted at .surl/<folder>, with a read-only StateRoot form
