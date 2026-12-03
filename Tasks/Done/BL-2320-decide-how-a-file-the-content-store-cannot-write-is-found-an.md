---
id: BL-2320
title: Decide how a file the content store cannot write is found and answered by each protocol
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2320 — Decide how a file the content store cannot write is found and answered by each protocol

## Goal

A new ADR, marked "Decided by Claude under Stewart's delegation", says what makes a file in the content store read-only, when `Surl.Content` finds it, and the exact answer SFTP, SCP, HTTP/1.1, HTTP/2, HTTP/3, FTP, TFTP and SMB give an upload to it, so the implementation tasks that depend on this one have nothing left to choose.

## Context

Conformance audit of 2026-12-03 against HEAD a5f4b331f, pinned reference curl 8.21.0
(`C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`)
and the pinned static build (`C:\UpstreamCurl\static-curl-8.21.0-windows-x86_64\curl.exe`) for
SMB, HTTP/2 and HTTP/3. A file in the data directory with the Windows read-only attribute set was
the upload target in every case:

| Protocol | Surl today | curl 8.21.0 today | Expected |
| --- | --- | --- | --- |
| SFTP | `OPEN` answered `HANDLE`; `CLOSE` answered `SSH_FX_FAILURE` "Access to the path is denied", which libssh2 only logs | exit 0, file unchanged (false success) | `OPEN` answered `SSH_FX_PERMISSION_DENIED`, curl exit 9 |
| SCP | refuses only after taking the data | exit 0 / late failure | `\x01` reply to the `C` line, curl exit 25 |
| HTTP/1.1 PUT | connection reset ("Exchange ended because the protocol server threw UnauthorizedAccessException") | exit 56 | `403 Forbidden` (a recorded canned 403 to PUT makes curl exit 0) |
| HTTP/2, HTTP/3 PUT | stream never answered | curl hangs | `403 Forbidden` |
| FTP STOR | `150`, data connection reset, then `451` | exit 18 | refusal before `150`; `553` measured with `Record-CurlExchange.ps1` gives exit 25 "Failed FTP upload: 553" |
| TFTP WRQ | `OACK`, `DATA 1`, session dies with no `ERROR` | exit 28 | `ERROR` code 2 (access violation), curl exit 69 |
| SMB NT_CREATE for writing | connection reset | exit 56 | status `0x00050001` (ERRDOS/ERRnoaccess), curl exit 9 (curl 8.21.0 `lib/smb.c`) |

Shared root cause: `ContentStore` (`Foundation/Surl.Content.UnitLibrary/ContentStore.cs`) never
asks whether the target can be written. `OpenUploadAsync` opens a session in a temporary dot-file,
and only `ContentUploadSession.CommitAsync` (`IContentFileSystem.MoveFileReplacing`, i.e.
`File.Move(..., overwrite: true)` in `DiskContentFileSystem`) throws `UnauthorizedAccessException`.
`WriteUploadAsync`/`AppendUploadAsync` fail the same way at the rename. On Linux and macOS a
rename over a file without write permission in a writable directory succeeds, so today the same
upload is refused on Windows and accepted elsewhere.

What the code already does with `ContentUploadOpeningResult.NotPermitted` /
`ContentUploadResult.NotPermitted` (so reusing it costs each protocol little):
- SFTP `SftpSession.Writes.cs` `RefuseOpening`: `SSH_FX_PERMISSION_DENIED` "Permission denied".
- SCP `ScpUploadHandler.cs` `Refusal`: "Permission denied" refusal before `ScpReply.Ok`.
- HTTP `HttpRequestAnswerer.Uploads.cs` `UploadNotOpened`: `403 Forbidden` under `--allow-uploads` (ADR-0133 decision 2.3, ADR-0102's table).
- SMB `SmbSession.cs` `OpenForWritingAsync`: `SmbStatus.NoAccess` "ERRnoaccess".
- TFTP `TftpWriteTransfer.cs` `AnswerAsync`: `ERROR 2`, but only after the upload stream has sent `OACK`/`ACK 0` and read blocks.
- FTP `FtpCommandResponder.cs` `FindUploadRefusal` answers `550 Not permitted` before `150`, but only for what it can see without the store; `ReceiveUploadAsync` turns a thrown file-system failure into `451` after `150`.

Related ADRs to read: ADR-0006 section 5 (uploads via a temporary file), ADR-0052 (FTP; it pins
the listing mode `-rw-r--r--` because "the store has no permissions"), ADR-0054 (SSH; decision 9
answers for `OPEN`, the same fixed-mode reasoning for `longname`), ADR-0133 (HTTP PUT), ADR-0102,
ADR-0129 (out-of-space fault), and the SMB and TFTP ADRs found from
`Documentation/Planning/Decisions/README.md`. Upstream: https://curl.se/libcurl/c/libcurl-errors.html
(9 `CURLE_REMOTE_ACCESS_DENIED`, 25 `CURLE_UPLOAD_FAILED`, 69 `CURLE_TFTP_PERM`, 92 `CURLE_HTTP2_STREAM`).

Stand-in: a test needs to put a read-only file in the store (in memory too) to prove its client
handles a refused upload. Today nothing in `ContentStore.Control.cs` (`SeedFileAsync`,
`SeedFolder`) or `Surl.Api` (`SurlServerFiles`) can make one.

## Acceptance criteria

- [x] A new ADR in `Documentation/Planning/Decisions/` (next free number, listed in its `README.md`) decides what "read-only" means for `DiskContentFileSystem` (Windows `FileAttributes.ReadOnly`; on Linux and macOS no owner-write bit in `File.GetUnixFileMode`) and for `InMemoryContentFileSystem` (a per-file flag), the name and default of the `IContentFileSystem` member that reports it, and that a share-wide or account-wide refusal stays what it is today.
- [x] It decides that `OpenUploadAsync`, `WriteUploadAsync` and `AppendUploadAsync` refuse a read-only target before a temporary file is created or a byte is read, which result member they return (reuse `NotPermitted` or add one, with the reason), what a commit or rename that throws `UnauthorizedAccessException` returns, and which public `ContentStore` member lets FTP and TFTP ask before they answer `150` or `OACK`.
- [x] It has one row per protocol (SFTP, SCP, HTTP/1.1, HTTP/2, HTTP/3, FTP, TFTP, SMB) giving the exact reply to an upload to a read-only file and the curl 8.21.0 exit code, using the table above as evidence; for FTP it chooses between `550` (Surl's existing "not permitted") and `553` and says why (both give exit 25 for `STOR` in curl 8.21.0 `lib/ftp.c`; check it).
- [x] It decides how an HTTP/2 stream and an HTTP/3 request stream end when the answerer throws (today: never answered, curl hangs), e.g. `RST_STREAM INTERNAL_ERROR` / `H3_INTERNAL_ERROR` (0x0102), with RFC 9113 section 5.4.2 and RFC 9114 section 8.1 cited, and the curl exit code expected.
- [x] It amends ADR-0052 and ADR-0054 with a dated `## Amendment` each: a read-only file lists with mode `-r--r--r--` in FTP `LIST` and SFTP `longname` (and, for SFTP, the `ATTRS` permissions the ADR picks), since upstream case 613's datacheck expects `-r-???????`.
- [x] It decides how a test makes a stored file read-only: a `ContentStore` control member, the `Surl.Api` method on `SurlServerFiles`, and the control-endpoint and `Surl.Mcp` surface (or that those two follow later), with names, so BL-2322 and its followers can implement them as written.

## Notes

Implementation tasks filed with this one depend on it: Content (open-time refusal, listing flag,
test control), SFTP, SCP, HTTP, HTTP/2, HTTP/3, FTP, TFTP, SMB, FTP and SFTP listing modes,
`Surl.Api` seeding, and the pinned-curl measurement run. If this ADR chooses differently from a
detail written in one of those tasks, the ADR wins; append a Log line to that task saying so.

Done 2026-12-03: ADR-0198, Amendment 2 on ADR-0052 and on ADR-0054, and the README index rows.
No code changed.

Where ADR-0198 differs from or adds to the tasks that depend on this one (the ADR wins):
- BL-2321: the store also refuses `DeleteFile` and `RenameEntry` onto a read-only file, and maps
  a seam `UnauthorizedAccessException` from staging, not only from the rename, to `NotPermitted`.
- BL-2322: adds `IContentFileSystem.SetFileReadOnly`; `ContentFileStatus` gains `IsReadOnly` too;
  new `StoreChange.MadeReadOnly` and `MadeWritable`, so its `touches` also needs
  `Foundation/Surl.Protocol.Abstractions` (library and tests, whose test pins the last member);
  seeding over and the test's delete of a read-only file succeed.
- BL-2326, BL-2327: the note text is fixed by ADR-0198 decision 4 and needs a prefix in
  `LevelledExchangeLogFactory`, so `touches` also needs `Foundation/Surl.Output` (library and
  tests); on HTTP/2 an `IOException` also gets the reset.
- BL-2328: also FTP `DELE` of a read-only file answers `550 Not permitted`.
- BL-2329: the unexpected-exception packet is `ERROR` 0 `The file could not be written.`, then the
  exception goes on.
- BL-2330: curl 8.21.0 `lib/smb.c` gives 9 only for `ERRnoaccess`; other non-zero open statuses
  give 78. A refusal at `CLOSE` is ignored by curl (exit 0).
- BL-2331: `LIST` of one named file takes the flag from `ContentFileStatus`.
- BL-2333: `SurlFolderEntry` and `ComposedFolderEntry` gain `IsReadOnly`.
- BL-2334: routes are `PUT` and `DELETE /v1/read-only-files/{path}`, no JSON body.
- Not filed yet: the `surl-mcp` tool `set_file_read_only`; a glossary entry for "read-only file".

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. ADR-0198 decides how a read-only file is found and what SFTP, SCP, HTTP/1.1-3, FTP, TFTP and SMB answer; build clean, fast tests green
