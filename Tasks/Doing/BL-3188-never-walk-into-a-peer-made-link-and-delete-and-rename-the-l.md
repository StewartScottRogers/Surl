---
id: BL-3188
title: Never walk into a peer-made link, and delete and rename the link itself in every protocol
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3112]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3188 — Never walk into a peer-made link, and delete and rename the link itself in every protocol

## Goal

No recursive walk enters a peer-made link, and a delete or rename of one in FTP and WebDAV acts on the link.

## Context

Part of BL-3090; ADR-0242 decisions 5 and 8. `ContentDirectoryEntry.IsPeerLink` (BL-3112) marks them. Walkers: WebDAV `DeleteAnswerer`, `CopyMoveAnswerer` and `PropfindAnswerer`; the S3, Azure Storage and Cloud Storage bucket walks. A collection delete must also remove the dangling links that listings leave out. FTP `DELE` and `RMD` may look up the entry kind before they call the store.

## Acceptance criteria

- [ ] Each walker has a test with a directory link to its own parent: it ends and lists nothing through the link.
- [ ] A WebDAV `DELETE` of a collection holding a live and a dangling link succeeds and leaves the targets.
- [ ] FTP `DELE` of a link removes the link and `RMD` of a directory link is refused, as ADR-0242 says.
- [ ] `Measure-CodeQuality.ps1` reports no failing member for each library changed, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
