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
completed:
---
# BL-3001 — Give an object metadata change the ID of its exchange

## Goal

A test can tie a stored or forgotten object metadata entry to the request that made it.

## Context

Found by BL-2991 by reading the code: `ObjectMetadataIndex.StoreAsync` and `ForgetFolderObjectAsync` publish `StoreChangedEvent` (`MetadataStored`, `Deleted`) with a null `ExchangeId` and take no `ContentCaller`. Callers are the S3, Azure Storage, Google Cloud Storage and OCI registry servers, and any HTTP path that stores metadata.

## Acceptance criteria

- [ ] A named test that failed before the fix shows an upload with user metadata recording `MetadataStored` with the ID of its exchange.
- [ ] Every server that calls `StoreAsync` or `ForgetFolderObjectAsync` passes its exchange.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
