---
id: BL-3211
title: List a peer-made link to a file in the object-storage listings, as its target
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3211 — List a peer-made link to a file in the object-storage listings, as its target

## Goal

ListObjectsV2, List Blobs and Cloud Storage List Objects list a peer-made link to a file as that file, as ADR-0242 decision 8 says.

## Context

Found in BL-3188: the S3 listing leaves a file link out, and Cloud Storage does too; the object index is read by the link's own path, where no file is. Azure was not tried. Check GET and HEAD of a file link as well. Start at `S3ListPage`, `GcsListPage`, `AzureListPage` and `ObjectMetadataIndex`.

## Acceptance criteria

- [x] Each of the three listings has a test with a link to a file that lists it with the target's size.
- [x] `Measure-CodeQuality.ps1` reports no failing member for each library changed and the fast tests pass.

## Notes

- The cause was the object index being read by the link's own path. `ContentStore.ObjectMetadataKeyAfterLinks` now gives the
  target's key when a peer-made link was followed (a middle segment too), and the three properties readers use it, so
  GET, HEAD and the listings (Data Lake List Paths included) answer the target and its stored metadata. Foundation was
  added to `touches` for that method; no task in Doing touched it.
- Writes that record metadata through a link still key by the link's path; filed as a follow-up.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. A peer-made link to a file is listed and read as its target in the S3, Azure and Cloud Storage servers; BL-3220 covers writes through a link
