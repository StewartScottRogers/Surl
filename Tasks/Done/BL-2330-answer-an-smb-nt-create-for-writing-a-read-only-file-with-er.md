---
id: BL-2330
title: Answer an SMB NT_CREATE for writing a read-only file with ERRDOS/ERRnoaccess
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321]
touches: [Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2330 — Answer an SMB NT_CREATE for writing a read-only file with ERRDOS/ERRnoaccess

## Goal

An SMB `NT_CREATE_ANDX` asking for write access to a file the content store holds read-only is answered with status `0x00050001` (ERRDOS/ERRnoaccess), so curl 8.21.0 exits 9 (`CURLE_REMOTE_ACCESS_DENIED`) with the file unchanged, and no later `WRITE`/`CLOSE` failure resets the connection.

## Context

Audit 2026-12-03 (HEAD a5f4b331f) with the pinned static build
`C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe` (the reference mingw build has no SMB;
ADR-0030): `curl -T up.txt -u user:pass smb://.../share/ro.txt` with `ro.txt` read-only. The
connection was reset: curl exit 56. Expected `0x00050001` and exit 9: curl 8.21.0 `lib/smb.c`
maps any non-zero status of the open to `CURLE_REMOTE_ACCESS_DENIED`.

`SmbSession.cs` `OpenForWritingAsync` (around line 419) already answers `SmbStatus.NoAccess`
"ERRnoaccess" when `OpenUploadAsync` returns no session (other than `NoSuchDirectory`), so after
BL-2321 the open is refused; pin it and map any new ADR result member. Then make the
`WRITE_ANDX`/`CLOSE` path (`WriteUploadAsync` around line 604 and the commit on close) answer a
commit-time refusal (file made read-only after the open) with `ERRnoaccess` instead of throwing.

Stand-in: no event change; the refusal comes from the shared content store.

## Acceptance criteria

- [x] An `SmbProtocolServerUploadTests` test with a read-only file in an in-memory store shows `NT_CREATE_ANDX` with write access answered with status `0x00050001` and no FID, bytes of the status field asserted.
- [x] A test shows `NT_CREATE_ANDX` for read access to the same file still answered with success.
- [x] A test shows a file made read-only after a successful open for writing answered `ERRnoaccess` at `CLOSE`, the connection still open for the next request and the file unchanged.
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

BL-2336 measures it end to end with the pinned static build.

Delivered 2026-12-03 (dark factory lane 4):

- ADR-0198 decision 3 served as the plan; no new ADR. The review was done in the session, since no production logic changed.
- No production code path changed: since BL-2321 the store answers `NotPermitted` at the open and at the commit, and `SmbSession` already maps both to `ERRnoaccess`. The tests pin it; they passed on first run. Comments and the library's CLAUDE.md now say so.
- `ContentUploadResult` gained no member (ADR-0198 decision 2), so there was nothing new to map.
- The tests mark the file through a fake, `UnitTestReadOnlyFileContentFileSystem` over the in-memory file system, because the public control that marks a file is BL-2322's and is not built yet.
- Gates: `dotnet build -warnaserror` clean on the whole solution; SMB tests 235 of 235; `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smb.UnitLibrary` 0 failing members. In the full fast run one NATS test failed and passed on rerun of its project (filed BL-2355).

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: curl exits 9 only for ERRnoaccess; any other non-zero open status gives 78. A refusal found at CLOSE leaves curl at exit 0 (decision 3).
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. SMB open for writing a read-only file is answered ERRnoaccess with no FID, a late mark ERRnoaccess at CLOSE with the connection open
