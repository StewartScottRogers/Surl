---
id: BL-3132
title: Let a test set an entry's owner through Surl.Api, the control endpoint and Surl.Mcp
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3111]
touches: [Application/Surl.Composition.Stores.UnitLibrary/ComposedStores.Content.cs, Application/Surl.Composition.Stores.UnitLibrary/ComposedFolderEntry.cs, Application/Surl.Composition.UnitLibrary/ComposedControlTarget.cs, Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3132 — Let a test set an entry's owner through Surl.Api, the control endpoint and Surl.Mcp

## Goal

A test sets an entry's owner and group through `Surl.Api`, the control endpoint and `Surl.Mcp`, and reads them in folder listings.

## Context

ADR-0241 decision 6: `SurlServerFiles.SetOwnerAsync`, `SurlFolderEntry.OwnerId` and `GroupId`, `PUT /v1/file-owners/{path}`, tool `set_file_owner`. Follow `SetFileReadOnly`'s path through the same files (ADR-0198 decision 6).

## Acceptance criteria

- [ ] Each of the three surfaces sets an owner that a following SFTP `STAT` or store listing reports.
- [ ] A missing path is refused on each surface as the read-only call refuses it.
- [ ] `Surl.Api`'s `README.md` names the new members, and the AI help or tool descriptions that list the control routes and MCP tools include them.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
