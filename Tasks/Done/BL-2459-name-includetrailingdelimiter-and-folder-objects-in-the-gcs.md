---
id: BL-2459
title: Name includeTrailingDelimiter and folder objects in the GCS JSON objects.list comment
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary/GcsJsonRequestAnswerer.cs]
requirement: FR-068
created: 2026-12-07
completed: 2026-12-07
---
# BL-2459 — Name includeTrailingDelimiter and folder objects in the GCS JSON objects.list comment

## Goal

The comment on `GcsJsonRequestAnswerer.ListObjectsAsync` lists every query parameter the JSON
`objects.list` applies, `includeTrailingDelimiter` included, and says folder objects are read.

## Context

`Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary/GcsJsonRequestAnswerer.cs:150`
reads "objects.list: a listing needs --list-directories; prefix, delimiter, offsets, maxResults
and pageToken." Since BL-2439 and BL-2440 (commits 7cad65627, 53202e988; ADR-0148 amendments 4
and 5) the method also reads the folder objects (`properties.ReadFolderObjectsAsync`) and, when
`GcsJsonListRequest.IncludesTrailingDelimiter`, adds `GcsListPage.PrefixObjects` to the items.
The project `CLAUDE.md` (line 87) and the matrix row GCSJ:ObjectsList-2 already say so.

## Acceptance criteria

- [x] The comment above `ListObjectsAsync` names `includeTrailingDelimiter` (with a `delimiter`,
      the real objects whose whole name is a common prefix are also items) and cites ADR-0148
      amendments 4 and 5.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

Found by the align-and-document audit of 2026-12-07 (changes since 2026-12-05).

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. objects.list comment names includeTrailingDelimiter and folder objects
