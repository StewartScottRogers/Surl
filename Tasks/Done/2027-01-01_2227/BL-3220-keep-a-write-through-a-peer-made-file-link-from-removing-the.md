---
id: BL-3220
title: Keep a write through a peer-made file link from removing the link and losing metadata
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3220 — Keep a write through a peer-made file link from removing the link and losing metadata

## Goal

An upload or metadata update at a peer-made link to a file changes the target and its metadata, and leaves the link, as ADR-0242 decision 8 says.

## Context

Found by reading the code in BL-3211; not reproduced by a test. The write paths (for example `S3PutObject` after the upload is committed) store metadata under the key of the path the client named. Behind a link no file is there, so the index answers that no file exists, and the S3 writer then calls `store.DeleteFile(mapping)`, which removes the link. The reads use `ContentStore.ObjectMetadataKeyAfterLinks`; the writes (PUT, the Cloud Storage JSON update, Azure Set Properties and the like) do not.

## Acceptance criteria

- [x] Each of the three servers has a test that uploads to a link to a file and finds the target replaced, the link kept and the sent Content-Type answered by a read.
- [x] `Measure-CodeQuality.ps1` reports no failing member for each library changed and the fast tests pass.

## Notes

- Reproduced by tests: metadata set through a link was dropped (Put, Create Path, Set Properties, flush, JSON patch, folder object), and a refused upload (metadata too large) removed the link. The index answering NoSuchFile alone did not remove it.
- Also found: a Data Lake rename of a link to a directory threw; fixed, with tests.
- A refused upload through a link now removes the written target and keeps the link (ADR-0242 Amendment 1).
- WebDAV dead properties and locks are keyed by request path: filed as a follow-up.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Object-storage writes through a peer-made link keep the target's metadata and never remove the link
