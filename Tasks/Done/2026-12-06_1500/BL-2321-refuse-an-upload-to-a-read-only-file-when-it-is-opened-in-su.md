---
id: BL-2321
title: Refuse an upload to a read-only file when it is opened in Surl.Content
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320]
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2321 — Refuse an upload to a read-only file when it is opened in Surl.Content

## Goal

`ContentStore.OpenUploadAsync`, `WriteUploadAsync` and `AppendUploadAsync` refuse a read-only target before any temporary file is created or byte read, a store member lets a protocol ask the same question before it answers, and a commit that meets a read-only target returns the refusal instead of throwing, as BL-2320's ADR decides.

## Context

Shared root cause of the 2026-12-03 audit's false success over SFTP and the resets, hangs and late
errors over SCP, HTTP/1.1/2/3, FTP, TFTP and SMB: a target the store cannot write is only found
when `ContentUploadSession.CommitAsync` (or `UploadAsync` for `WriteUploadAsync`) calls
`IContentFileSystem.MoveFileReplacing`, which throws `UnauthorizedAccessException` on Windows
(`DiskContentFileSystem.MoveFileReplacing` is `File.Move(source, destination, overwrite: true)`).
The evidence table is in BL-2320. Read the ADR BL-2320 wrote before starting; its names win over
any written here.

Where to work, in `Foundation/Surl.Content.UnitLibrary`:
- `IContentFileSystem.cs`: add the member the ADR names (e.g. `bool IsReadOnlyFile(string path)`), a default interface member returning `false` like the existing read-only defaults, so no other implementer breaks.
- `DiskContentFileSystem.cs`: implement it (Windows `FileAttributes.ReadOnly`, elsewhere no `UnixFileMode.UserWrite`), `[ExcludeFromCodeCoverage]` with the same justification its other disk members carry, covered by an `Integration` test in `DiskContentFileSystemTests`.
- `InMemoryContentFileSystem.cs`: a per-file flag on `StoredEntry` and an implementation; how a caller sets it is BL-2322's (add only an internal setter here if tests need it).
- `ContentStore.cs`: `UploadOpeningResult` and `UploadAsync` check it first for an existing file; add the public query the ADR names for FTP's `FindUploadRefusal` and TFTP's write request.
- `ContentUploadSession.cs` `CommitAsync` / `CommitRefusalAsync`, and `UploadAsync`'s rename: an `UnauthorizedAccessException` from the rename deletes the temporary file and returns the ADR's result.

Stand-in: no event-stream change (a refused upload publishes no `StoreChange`, as today); the
refusal works identically for the in-memory store a `Surl.Api` test uses, which is why the flag
lives in the file system seam and not in a disk-only check.

## Acceptance criteria

- [x] `IContentFileSystem` has the ADR's read-only member with a default of `false`, implemented by `DiskContentFileSystem` and `InMemoryContentFileSystem`; `DiskContentFileSystemTests` (TestCategory `Integration`) shows a file with the read-only attribute (Windows) or mode `0444` (elsewhere) reported read-only, platform-neutral.
- [x] `ContentStoreTests` show `OpenUploadAsync` on a read-only file returning the ADR's refusal with no session and no `.surl-upload-*` file left in the in-memory file system, for every `ContentUploadOpening` combination that would otherwise open it.
- [x] `ContentStoreTests` show `WriteUploadAsync` and `AppendUploadAsync` to a read-only file returning the refusal with not one byte read from the source stream (a stream that throws on read proves it).
- [x] A test shows a file made read-only after `OpenUploadAsync` succeeded makes `CommitAsync` return the refusal, delete the temporary file and keep the target byte for byte; the same for `WriteUploadAsync`'s rename.
- [x] The public query the ADR names answers `true`/`false` for a read-only file, a writable file, a missing file and a refused mapping, each in a named test.
- [x] `dotnet build Foundation/Surl.Content.UnitLibrary -warnaserror` is clean and the library keeps 100% line and branch coverage, complexity at most 10 and CRAP at most 30; no new fast test needs `TestCategory=Integration`.

## Notes

The protocol tasks BL-2323 to BL-2330 depend on this one. Out of scope here: listing a read-only
file and letting a test mark one (BL-2322).

Delivered 2026-12-03 (dark factory lane 1):

- Plan: ADR-0198 decisions 1 and 2 served as the plan. Stages run in the session, tests written
  beside the code rather than first; review by `code-reviewer`. Conformance against pinned curl is
  BL-2335 and BL-2336, as the ADR says.
- Built `IContentFileSystem.IsReadOnlyFile` only; `SetFileReadOnly` is BL-2322's, so memory has an
  internal `SetReadOnly` for tests. The public query is `ContentStore.IsReadOnlyFile(mapping)`.
- Also done per the Log line: `DeleteFile` and `RenameEntry` onto a read-only file are
  `NotPermitted`; `UnauthorizedAccessException` from staging or the rename is `NotPermitted`.
- A temporary file that never opened is not deleted (nothing was created); some test file systems
  that throw on open implement no `DeleteFile`.
- `touches` widened to `Surl.Protocol.Ssh.UnitTests` (no task in Doing names it): two tests pinned
  "write failed" for an access refusal at the open, which ADR-0198 decision 2 makes
  "Permission denied".
- A seed over a read-only file now answers `NotPermitted`; BL-2322 makes a seed clear the mark.
- `HiddenShareNamesFolderWatch.TouchRootIfChangedFrom` was at 80% branch on the untouched HEAD
  (measured); its condition is rewritten with patterns, and the library is back at 100/100.
- Follow-ups from review: BL-2353 (OCI and Azure Data Lake callers), BL-2354 (case-only rename).
- The Linux and macOS mode test was not run: this lane is Windows, and `ci.yml` filters out
  `Integration` tests other than the upstream cases.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: also refuse DeleteFile and RenameEntry onto a read-only file, and map UnauthorizedAccessException from staging as well as from the rename (decision 2).
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. ContentStore refuses uploads, deletes and replacing renames on a read-only file before anything is staged, and answers ContentStore.IsReadOnlyFile
