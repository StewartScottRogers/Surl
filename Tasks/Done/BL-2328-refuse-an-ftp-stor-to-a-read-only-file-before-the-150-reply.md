---
id: BL-2328
title: Refuse an FTP STOR to a read-only file before the 150 reply
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2320, BL-2321]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2328 — Refuse an FTP STOR to a read-only file before the 150 reply

## Goal

`STOR` and `APPE` (and a restarted `STOR` after `REST`) to a file the content store holds read-only are refused with the reply BL-2320's ADR picks (`550` or `553`) before `150` and before the data connection is used, so curl 8.21.0 exits 25 "Failed FTP upload: <code>" with the file unchanged.

## Context

Audit 2026-12-03 (HEAD a5f4b331f, curl 8.21.0 `C:\Program Files\Git\mingw64\bin\curl.exe` SHA-256
`0E773709...8778`): `curl -T up.txt ftp://.../ro.txt` with `ro.txt` read-only. Surl sent `150`,
reset the data connection when the rename threw, then `451 Cannot write the file`: curl exit 18.
A `553` before `150`, recorded with `Record-CurlExchange.ps1`, makes curl exit 25
"Failed FTP upload: 553".

`FtpCommandResponder.cs` `FindUploadRefusal` (around line 748) refuses what it can see before the
data connection (uploads off, no parent directory, a bad restart offset, no `PASV`/`PORT`), with
`NotPermitted = "550 Not permitted"`. Add the read-only check there with the `ContentStore` query
BL-2321 adds, answering with the ADR's code and text. Keep `ReceiveUploadAsync`'s commit path safe:
a `ContentUploadResult` refusal from a file made read-only during the transfer must be answered in
`AnswerUploadResultAsync` with the ADR's reply after the transfer, not `451` with a reset.

Stand-in: no event change; the refusal comes from the shared content store.

## Acceptance criteria

- [x] An `FtpUploadTests` test with a read-only file in an in-memory store shows `STOR ro.txt` answered with the ADR's exact reply line, no `150`, and no data connection accepted or read.
- [x] The same for `APPE ro.txt` and for `REST <length>` then `STOR ro.txt`, each in a named test.
- [x] A test shows a file made read-only after `150` answered with the ADR's reply after the transfer, the data connection closed (not reset) and the file unchanged.
- [x] `STOR` to a writable file and to a new name still answers `150` then `226`, by an existing or new test.
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30; no new test needs `TestCategory=Integration`.

## Notes

The exit code end to end is measured in BL-2335.

Delivered 2026-12-03 (dark factory lane 4):

- ADR-0198 decision 3 served as the plan; stages run in the session, tests written beside the
  code. Review by `code-reviewer`; its two findings (a missing `RNTO` onto a read-only file
  test, an overstated test-fake summary) are fixed.
- `FindUploadRefusal` asks `ContentStore.IsReadOnlyFile` after the parent-directory check and
  before the `REST` offset and data connection checks. `DELE` of a read-only file is
  `550 Not permitted`.
- A file marked after `150` needed no code: the store returns `NotPermitted`, which
  `AnswerUploadResultAsync` already answers `550 Not permitted`, closing the data connection.
- The store has no public way to mark a file yet (BL-2322), so the tests use
  `UnitTestReadOnlyFilesContentFileSystem` over the in-memory file system.
- `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary`: 0 failing members. Its first
  run died on an internal MSBuild error (MSB0001); the second passed.

## Log

- 2026-12-03: Created.
- 2026-12-03: ADR-0198 (BL-2320) wins where this task differs: FTP DELE of a read-only file also answers "550 Not permitted" (decision 3).
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. FTP STOR, APPE and restarted STOR to a read-only file are refused 550 before 150; DELE of one is 550 Not permitted
