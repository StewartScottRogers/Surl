---
id: BL-2222
title: Answer a Cloud Storage object under a hidden share's name as one under a root name
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2219]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-12-02
---
# BL-2222 — Answer a Cloud Storage object under a hidden share's name as one under a root name

## Goal

A denied caller's Cloud Storage object under a hidden share's name takes a metadata update and keeps its metadata as one under a root name does.

## Context

ADR-0194. `GcsIndexKey.Of` gives no key whenever the first segment names a share, whoever asks. So a denied
caller's `PATCH` or `PUT` of such an object's metadata is `403 forbidden` (`GcsJsonObjectUpdate`) where a root
name's is `200`, its user metadata is not kept, and a zero-byte `x/` records no folder object (`GcsPutObject`), so
a listing omits it. BL-2219 settles how Content tells S3 apart; use the same. Found reviewing BL-2137; read from
the source, not run.

## Acceptance criteria

- [x] A `Surl.Extended.Protocol.GoogleCloudStorage.UnitTests` test shows a denied caller's metadata update under a hidden share's name gets the status one under a root name gets.
- [x] A test shows the metadata of the share's own object at the same key is unchanged by it.

## Notes

Used ContentStore.ObjectMetadataKeyFor (BL-2219) via GcsIndexKey; ADR-0194 amendment 1 text is BL-2303.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Cloud Storage keys a denied caller's object under a hidden share's name as under a root name (GcsIndexKey via ContentStore.ObjectMetadataKeyFor)
