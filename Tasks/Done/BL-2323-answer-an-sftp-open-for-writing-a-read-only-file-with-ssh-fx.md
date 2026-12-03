---
id: BL-2323
title: Answer an SFTP OPEN for writing a read-only file with SSH_FX_PERMISSION_DENIED
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2323 — Answer an SFTP OPEN for writing a read-only file with SSH_FX_PERMISSION_DENIED

## Goal

An SFTP `OPEN` with `WRITE` for a file the content store holds read-only is answered `SSH_FXP_STATUS` `SSH_FX_PERMISSION_DENIED` (3), so curl 8.21.0 exits 9 instead of 0 with the file unchanged.

## Context

Audit 2026-12-03 (HEAD a5f4b331f, curl 8.21.0 `C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256
`0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`), `curl -T up.txt sftp://.../ro.txt`
with `ro.txt` read-only in the data directory: Surl answered `OPEN` with `HANDLE`, took the
`WRITE`s, and answered `CLOSE` with `SSH_FX_FAILURE` "Access to the path is denied". libssh2 only
logs a failed close, so curl exited 0: a false success, severity blocker.

After BL-2321, `ContentStore.OpenUploadAsync` returns the ADR's refusal for a read-only target.
`SftpSession.Writes.cs` `RefuseOpening` already maps `ContentUploadOpeningResult.NotPermitted` to
`SftpStatusCode.PermissionDenied` "Permission denied"; if BL-2320's ADR added a new result member,
map it here to the same status. Also look at `SETSTAT`/`FSETSTAT`, `REMOVE` and `RENAME` over a
read-only file and do what the ADR says for them, or file a task if it says nothing.

Stand-in: no store or event change here; the refusal comes from the shared content store, so a
read-only file marked through BL-2322 is refused over SFTP exactly as one on disk.

## Acceptance criteria

- [x] An `SftpSessionTests.Writes.cs` test with an in-memory store holding a read-only file shows `OPEN` with `WRITE|CREAT|TRUNC` answered with an `SSH_FXP_STATUS` of code 3 and message "Permission denied", the exact bytes asserted, and no handle issued.
- [x] The same for `WRITE|APPEND` and for `WRITE` without `CREAT`, each in a named test.
- [x] A test shows the file's bytes unchanged and no `.surl-upload-*` file left after the refused `OPEN`.
- [x] The behaviour of `SETSTAT`, `REMOVE` and `RENAME` on a read-only file matches the ADR, each pinned by a test, or the Notes name the task filed for it.
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

curl's mapping: libssh2 `LIBSSH2_FX_PERMISSION_DENIED` becomes `CURLE_REMOTE_ACCESS_DENIED` (9)
in curl 8.21.0 `lib/vssh/libssh2.c` `sftp_libssh2_error_to_CURLE`; BL-2335 measures it end to end.

Delivery (2026-12-03):

- `OPEN` needed no production change: since BL-2321 the store answers `NotPermitted`, which `RefuseOpening` already maps to code 3. BL-2320 (ADR-0198) added no result member.
- One production change: `FSETSTAT` with `SIZE` on a handle of a read-only file answered `SSH_FX_FAILURE` "Handle not open for writing"; ADR-0198 decision 3 says `SSH_FX_PERMISSION_DENIED`. `ResizeThroughHandleAsync` now asks `ContentStore.IsReadOnlyFile`, which also covers a file marked after its upload opened.
- `SETSTAT`, `REMOVE` and `RENAME` already matched ADR-0198; each is now pinned by a test in `SftpSessionTests.Writes.cs`. No follow-up filed.
- The in-memory file system cannot be marked read-only from outside `Surl.Content` until BL-2322, so the tests use `UnitTestReadOnlyContentFileSystem`.
- No new ADR (ADR-0198 and ADR-0054 Amendment 2 already decide this). No separate planner or reviewer agents for a six-line change. End-to-end curl measurement is BL-2335.
- Gates: build clean, fast tests 28990 passed, 0 failed, 3 skipped; `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. SFTP refuses opening, resizing or removing a read-only file with SSH_FX_PERMISSION_DENIED and leaves it unchanged
