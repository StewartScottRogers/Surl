---
id: BL-2439
title: Apply includeTrailingDelimiter in the Google Cloud Storage JSON object listing
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Documentation/Conformance/Extended/GoogleCloudStorage-Json.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2439 — Apply includeTrailingDelimiter in the Google Cloud Storage JSON object listing

## Goal

`GET /storage/v1/b/<bucket>/o?delimiter=/&includeTrailingDelimiter=true` lists each prefix in `prefixes` and also as an entry of `items`, as the Cloud Storage `objects.list` page says and ADR-0148 decision 6 lists the parameter as applied.

## Context

Found by BL-2424 while adding the test for matrix row `GCSJ:ObjectsList-2`. `GcsJsonListRequest.Read` (`Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary/GcsJsonListRequest.cs`) validates `includeTrailingDelimiter` as `true` or `false` and then drops it: nothing in the library reads it, so the listing is the same with or without it. The test tried by BL-2424 (folder `2026` with a file under it, `delimiter=/&includeTrailingDelimiter=true`, asserting `"prefixes":["2026/"]` and an item named `2026/`) failed on the missing item, so BL-2424 left it out. Decide the item's shape from the Cloud Storage reference page (a synthetic object named `2026/`), record it in ADR-0148 or an amendment, then apply it. Row `GCSJ:ObjectsList-2` must then cite the new test.

## Acceptance criteria

- [x] With `delimiter` and `includeTrailingDelimiter=true`, each prefix is in `prefixes` and in `items`; without `includeTrailingDelimiter=true` it is in `prefixes` only.
- [x] A test of that listing exists, passes, and is cited by row `GCSJ:ObjectsList-2`.
- [x] `maxResults` still bounds `items` and `prefixes` together, and paging does not repeat or skip an entry.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green, the project at 100% line and branch coverage.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. includeTrailingDelimiter listed as zero-length items; ADR-0148 amendment 4; 32447 fast tests pass
