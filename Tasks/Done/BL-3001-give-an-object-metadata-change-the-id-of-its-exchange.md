---
id: BL-3001
title: Give an object metadata change the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Protocols/FileTransfer, Protocols/Http/Surl.Protocol.Http.UnitLibrary]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3001 — Give an object metadata change the ID of its exchange

## Goal

A test can tie a stored or forgotten object metadata entry to the request that made it.

## Context

Found by BL-2991 by reading the code: `ObjectMetadataIndex.StoreAsync` and `ForgetFolderObjectAsync` publish `StoreChangedEvent` (`MetadataStored`, `Deleted`) with a null `ExchangeId` and take no `ContentCaller`. Callers are the S3, Azure Storage, Google Cloud Storage and OCI registry servers, and any HTTP path that stores metadata.

## Acceptance criteria

- [x] A named test that failed before the fix shows an upload with user metadata recording `MetadataStored` with the ID of its exchange.
- [x] Every server that calls `StoreAsync` or `ForgetFolderObjectAsync` passes its exchange.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- `ObjectMetadataIndex` has overloads taking the server's `ContentCaller` (ADR-0168 amendment). S3, Azure Storage and Google Cloud Storage call them everywhere. The OCI registry and the HTTP servers call none of the three methods. `StoreFolderObjectAsync` published the same way and is fixed too.
- Tests failed on the missing exchange ID before the fix (`ServeAsync_PutBlobWithUserMetadata_RecordsMetadataStoredOnTheExchange` and its S3, Cloud Storage and index counterparts).
- Coverage (Measure-CodeQuality.ps1, 2026-12-24): 100% line and branch, 0 failing members, for Surl.Content and the S3, Azure Storage and Google Cloud Storage UnitLibrary projects.
- Not checked on the built surl: an exchange ID is visible on the event stream, which the tests read.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Fixed and measured.
- 2026-12-24: Doing -> Done. Object metadata changes made by S3, Azure Storage and Cloud Storage name their exchange.
