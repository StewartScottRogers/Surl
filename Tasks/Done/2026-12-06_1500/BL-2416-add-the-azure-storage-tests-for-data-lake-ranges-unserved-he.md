---
id: BL-2416
title: Add the Azure Storage tests for Data Lake ranges, unserved headers, listing order and include values
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests, Documentation/Conformance/Extended/AzureStorage.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2416 — Add the Azure Storage tests for Data Lake ranges, unserved headers, listing order and include values

## Goal

Four AzureStorage matrix rows that claim more than their tests assert are proved by new tests.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first; if one is wrong, say so in the Log and skip it. BL-2417 edits other rows of the same matrix after this one.

1. **PathRead-3**: no Data Lake test asserts `206` or `416`. Add `AzureDataLakeRequestAnswererTests.ServeAsync_PathReadWithARange_Is206WithContentRange` (`Range: bytes=0-4` on an 11-byte file: `206`, `Content-Range: bytes 0-4/11`, body `hello`) and `ServeAsync_PathReadWithAnUnsatisfiableRange_Is416InvalidRange`.
2. **Surl-Operations-3**: `x-ms-encryption-scope`, `x-ms-owner`, `x-ms-group`, `x-ms-permissions`, `x-ms-umask`, `x-ms-structured-body`, `x-ms-expiry-option` are in `AzureRequestChecks.cs:21-22` but untested. Add data rows to `ServeAsync_HeaderForAnUnservedFeature_Is400UnsupportedHeader` (Data Lake owner and umask on a `?resource=file` PUT).
3. **ListBlobs-2** "ascending UTF-8 byte order": add a listing test with names whose ordinal and UTF-8 orders differ (`B`, `a`, `é`, a name past U+FFFF).
4. **Surl-Listing-1** "`include` values naming features Surl lacks add nothing": add a test with `include=snapshots,versions,deleted` asserting `200` and the same listing as without it.

## Acceptance criteria

- [x] The tests of items 1 to 4 exist and pass.
- [x] PathRead-3, Surl-Operations-3, ListBlobs-2 and Surl-Listing-1 cite them.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Eight new Azure Storage tests (Data Lake 206/416, owner/umask, unserved blob headers, UTF-8 listing order, include values) pass; four matrix rows cite them
