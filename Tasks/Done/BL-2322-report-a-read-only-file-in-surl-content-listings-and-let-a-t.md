---
id: BL-2322
title: Report a read-only file in Surl.Content listings and let a test mark one
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321]
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2322 — Report a read-only file in Surl.Content listings and let a test mark one

## Goal

`ContentDirectoryEntry` and `ContentEntryStatus` say whether a file is read-only, and `ContentStore`'s control surface has the member BL-2320's ADR names that makes a stored file read-only or writable again, so the FTP and SFTP listings and `Surl.Api` can build on them.

## Context

BL-2321 adds the read-only member to `IContentFileSystem` and refuses uploads with it. Two
consumers still need the fact:
- Listings. `FtpListingFormat.LongLine` (`Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpListingFormat.cs:39`) and `SftpReply.LongName` (`Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs:157`) always write `-rw-r--r--` from a `ContentDirectoryEntry`. Upstream case 613's datacheck expects `-r-???????` for the file `test613.pl prepare` makes read-only.
- Tests using Surl as a stand-in, which need to put a read-only file in the (usually in-memory) store. `ContentStore.Control.cs` has `SeedFileAsync`, `SeedFolder` and `DeleteFileForTheTest`, nothing for this.

Records today: `ContentDirectoryEntry(string Name, ContentEntryKind Kind, long? Length, DateTimeOffset LastModifiedUtc)` and `ContentEntryStatus(ContentEntryKind Kind, long? Length, DateTimeOffset LastModifiedUtc)`. They are built in many libraries, so add the flag as an `init` property defaulting to `false`, not as a positional parameter, unless the ADR says otherwise.

Stand-in: marking a file read-only is a store change; whether it publishes a `StoreChange` on the
instance's event stream is the ADR's call (if it does, add the member and a test here). A reset
(`ResetAsync`) and a snapshot/restore (`TakeSnapshotAsync`/`RestoreAsync`) must carry the flag or
clear it as the ADR says.

## Acceptance criteria

- [x] `ContentDirectoryEntry` and `ContentEntryStatus` carry the read-only flag; `ListDirectory` and `GetEntryStatus` set it for a read-only file and leave it `false` for a writable file and a directory, each in a named `ContentStoreTests` test.
- [x] `ContentStore.Control.cs` has the ADR's member that marks a file read-only and writable again by request path; tests show it refusing a missing file and a directory with the result the ADR names, and an upload refused (BL-2321) after it and accepted after it is undone.
- [x] `ContentStoreSnapshot`/`RestoreAsync` and `ResetAsync` treat the flag as the ADR says, each shown by a test.
- [x] Any event the ADR assigns to marking a file is published and asserted in a test; if it assigns none, the member's XML doc says it publishes nothing.
- [x] `dotnet build Foundation/Surl.Content.UnitLibrary -warnaserror` is clean, every solution project still builds, and the library keeps 100% line and branch coverage, complexity at most 10 and CRAP at most 30.

## Notes

Followers: BL-2331 (FTP `LIST` mode), BL-2332 (SFTP `longname`), BL-2333 (`Surl.Api`), BL-2334
(control endpoint).

Delivered (lane 2, 2026-12-03):
- ADR-0198 decisions 5 and 6 are the plan, so no separate protocol-architect or review agent was run; the diff was self-reviewed (token budget).
- `IsReadOnly` on the three records; `IContentFileSystem.SetFileReadOnly` (disk and memory); `ContentStore.SetFileReadOnlyForTheTest`; `StoreChange.MadeReadOnly` and `MadeWritable`; snapshots carry the mark.
- Choice: `DiskContentFileSystem.SetFileReadOnly` throws `FileNotFoundException` for a directory or nothing, as the in-memory one does.
- A seam that reports a file read-only but does not implement `SetFileReadOnly` now throws `NotSupportedException` from a seed over it or a test delete of it; no production seam is like that.
- Measure-CodeQuality: both touched libraries 100% line and branch, 0 failing members. Content Integration tests on Windows: 28 passed, 9 skipped; the Unix mode branch is not run on Windows.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: add IContentFileSystem.SetFileReadOnly and ContentFileStatus.IsReadOnly; new StoreChange members MadeReadOnly and MadeWritable (touches widened to Surl.Protocol.Abstractions, one of whose tests pins the last enum member); seed and test delete override the mark (decisions 5, 6).
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. Content listings and statuses report read-only files, and a test can mark and unmark a stored file with SetFileReadOnlyForTheTest
