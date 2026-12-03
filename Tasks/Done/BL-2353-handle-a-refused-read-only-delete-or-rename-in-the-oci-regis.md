---
id: BL-2353
title: Handle a refused read-only delete or rename in the OCI registry and Azure Data Lake servers
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2321]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2353 — Handle a refused read-only delete or rename in the OCI registry and Azure Data Lake servers

## Goal

An OCI blob push refused because the blob file is read-only leaves no staging file behind, and a recursive Azure Data Lake delete that meets a read-only file answers the server's not-permitted reply.

## Context

Found reviewing BL-2321 (ADR-0198 decision 2: `ContentStore.DeleteFile` and `RenameEntry` onto a
read-only file now answer `NotPermitted`).
- `OciRepository.StoreBlobAsync` commits to `blobs/oci-upload-<id>` and then `RenameEntry`s onto
  the blob; a refused rename leaves the committed staging file, which is listed.
- `AzureDataLakeRequestAnswerer`'s recursive delete ignores each `DeleteFile` result, so it
  deletes the other files and answers `DirectoryNotEmpty`.

## Acceptance criteria

- [x] A test in `Surl.Extended.Protocol.OciRegistry.UnitTests` shows a push onto a read-only blob answered as not permitted with no `oci-upload-` file left.
- [x] A test in `Surl.Extended.Protocol.AzureStorage.UnitTests` shows a recursive delete over a read-only file answered with the server's existing not-permitted reply and the file kept.
- [x] Both libraries build with `-warnaserror` and keep 100% line and branch coverage.

## Notes

Marking a file read-only from another test project needs BL-2322's `SetFileReadOnly`, or a test
file system whose `IsReadOnlyFile` answers true.

- Delivered 2026-12-03 as a two-method fix, tests first; no new decision beyond ADR-0198 decision 2.
  `OciRepository.StoreBlobAsync` deletes the committed `oci-upload-<id>` file when the rename is refused.
- The recursive Data Lake delete stops at the first entry answered `NotPermitted` (chosen over carrying
  on, so a refused delete destroys as little as possible); entries deleted before it stay deleted.
- Tests report a file read-only through test file systems (`UnitTestReadOnlyContentFileSystem`,
  `UnitTestCountingContentFileSystem.ReadOnlyFiles`).
- Measured: both libraries 100% line and branch, 0 failing members; solution builds with `-warnaserror`.
- Filed BL-2358 (manifest delete by digest ignores a refused file delete).

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. OCI and Azure handle a refused read-only delete or rename
