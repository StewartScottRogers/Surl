---
id: BL-2479
title: Move the content store's control and operations out of ComposedStores into its own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2478]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2479 — Move the content store's control and operations out of ComposedStores into its own registration

## Goal

The content store, with its object metadata index, is its own `ISurlStore` registration class holding its reset,
snapshot, restore and its seed, read and list operations described as data. `ComposedStores`' content members
remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0164, ADR-0198 decision 6. In
`Application/Surl.Composition.UnitLibrary/ComposedStores.cs`: the inline `StoreKind.Content` registration,
`TakeContentSnapshotAsync`, `SeedFileAsync`, `ReadFileAsync`, `ListFolder`, `DeleteFileAsync`,
`SetFileReadOnlyAsync` and `SeedFolder`. Move them to a new `ContentStoreRegistration.cs`, following the existing
`*StoreRegistration.cs` classes. Describe its operations under the names ADR-0200 gives (for example `put_file`,
`read_file`, `list_folder`, `delete_file`, `set_read_only`, `create_folder`).

The typed `ComposedStores` members keep their signatures, because `Surl.Api`, `ComposedControlTarget` and
`Surl.Mcp` call them, and forward. Results, refusals, events and the `--directory` refusal stay the same.

## Acceptance criteria

- [ ] `ContentStoreRegistration` exists, and `ComposedStores` keeps only one-line forwards for the content members listed above.
- [ ] Every existing content test in `Surl.Composition.UnitTests` passes unchanged.
- [ ] A test runs each content operation through BL-2478's generic call and shows the same result, events and refusals as the typed member, a hidden path and a read-only file included.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: no wire byte changes.
- Stand-in: the content store becomes the worked example a new file-like store copies.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `put_file`, `read_file`, `list_folder`, `delete_file`, `set_read_only`, `create_folder`; arguments are the typed member's parameters in snake_case.
