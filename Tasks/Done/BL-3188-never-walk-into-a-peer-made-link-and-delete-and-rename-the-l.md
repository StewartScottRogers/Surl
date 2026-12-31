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
completed: 2026-12-31
---
# BL-3188 — Never walk into a peer-made link, and delete and rename the link itself in every protocol

## Goal

No recursive walk enters a peer-made link, and a delete or rename of one in FTP and WebDAV acts on the link.

## Context

Part of BL-3090; ADR-0242 decisions 5 and 8. `ContentDirectoryEntry.IsPeerLink` (BL-3112) marks them. Walkers: WebDAV `DeleteAnswerer`, `CopyMoveAnswerer` and `PropfindAnswerer`; the S3, Azure Storage and Cloud Storage bucket walks. A collection delete must also remove the dangling links that listings leave out. FTP `DELE` and `RMD` may look up the entry kind before they call the store.

## Acceptance criteria

- [x] Each walker has a test with a directory link to its own parent: it ends and lists nothing through the link.
- [x] A WebDAV `DELETE` of a collection holding a live and a dangling link succeeds and leaves the targets.
- [x] FTP `DELE` of a link removes the link and `RMD` of a directory link is refused, as ADR-0242 says.
- [x] `Measure-CodeQuality.ps1` reports no failing member for each library changed, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- PROPFIND has no deep walk (`Depth: infinity` is 403), so it needed only a test. A folder COPY leaves a directory link out.
- A recursive delete removes dangling links through the new `ContentStore.ListPeerLinksWhateverTheListingSwitchSays`
  (WebDAV, listings off) and `ListPeerLinks` (Data Lake, whose walk already needs listings). `Surl.Content` is outside `touches`.
- The Data Lake delete of a directory link with `recursive=true` emptied the link's target before this task; it removes the link now.
- Found, not changed: the S3 and Cloud Storage listings leave a link to a file out, as the object index reads the link's own path.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. No walk enters a peer-made link, and FTP and WebDAV delete and rename the link itself
