---
id: BL-3211
title: List a peer-made link to a file in the object-storage listings, as its target
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests]
requirement: none
created: 2026-12-31
completed:
---
# BL-3211 — List a peer-made link to a file in the object-storage listings, as its target

## Goal

ListObjectsV2, List Blobs and Cloud Storage List Objects list a peer-made link to a file as that file, as ADR-0242 decision 8 says.

## Context

Found in BL-3188: the S3 listing leaves a file link out, and Cloud Storage does too; the object index is read by the link's own path, where no file is. Azure was not tried. Check GET and HEAD of a file link as well. Start at `S3ListPage`, `GcsListPage`, `AzureListPage` and `ObjectMetadataIndex`.

## Acceptance criteria

- [ ] Each of the three listings has a test with a link to a file that lists it with the target's size.
- [ ] `Measure-CodeQuality.ps1` reports no failing member for each library changed and the fast tests pass.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
