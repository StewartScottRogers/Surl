---
id: BL-2479
title: Move the content store's control and operations out of ComposedStores into its own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Content.cs, Application/Surl.Composition.UnitLibrary/ContentStoreRegistration.cs, Application/Surl.Composition.UnitTests/ContentStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2479 — Move the content store's control and operations out of ComposedStores into its own registration

## Goal

The content store, with its object metadata index, is its own `ISurlStore` registration class holding its reset,
snapshot, restore and its seed, read and list operations described as data. `ComposedStores`' content members
remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0164, ADR-0198 decision 6. In
`Application/Surl.Composition.UnitLibrary/ComposedStores.Content.cs` (BL-2498 put them there):
`ContentRegistration()`, `TakeContentSnapshotAsync`, `SeedFileAsync`, `ReadFileAsync`, `ListFolder`, `DeleteFileAsync`,
`SetFileReadOnlyAsync` and `SeedFolder`. Move them to a new `ContentStoreRegistration.cs`, following the existing
`*StoreRegistration.cs` classes. Describe its operations under the names ADR-0200 gives (for example `put_file`,
`read_file`, `list_folder`, `delete_file`, `set_read_only`, `create_folder`).

The typed `ComposedStores` members keep their signatures, because `Surl.Api`, `ComposedControlTarget` and
`Surl.Mcp` call them, and forward. Results, refusals, events and the `--directory` refusal stay the same.

## Acceptance criteria

- [x] `ContentStoreRegistration` exists, and every member in `ComposedStores.Content.cs` is a one-line forward (`ContentRegistration()` returns the `ContentStoreRegistration`).
- [x] Every existing content test in `Surl.Composition.UnitTests` passes unchanged.
- [x] A test runs each content operation through BL-2478's generic call and shows the same result, events and refusals as the typed member, a hidden path and a read-only file included.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: the content store becomes the worked example a new file-like store copies.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `put_file`, `read_file`, `list_folder`, `delete_file`, `set_read_only`, `create_folder`; arguments are the typed member's parameters in snake_case.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two Composition projects to `ComposedStores.Content.cs` (BL-2498's partial file), the new `ContentStoreRegistration.cs` and the new test file `ContentStoreOperationsTests.cs` (put the generic-call tests there), so it runs beside the other store moves (BL-2480, BL-2481, BL-2501 to BL-2505). Do not edit `ComposedStores.cs`: the `content` field stays there until BL-2484, and the constructor already calls `ContentRegistration()`. Leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` to BL-2495. Loading the object metadata index through this class is BL-2506's.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Content store's control and operations live in ContentStoreRegistration; ComposedStores.Content members forward
