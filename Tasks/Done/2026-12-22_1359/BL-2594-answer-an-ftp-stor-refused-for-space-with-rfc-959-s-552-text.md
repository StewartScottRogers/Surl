---
id: BL-2594
title: Answer an FTP STOR refused for space with RFC 959's 552 text, Exceeded storage allocation
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpStoreExchangeTests.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpTlsTests.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpUploadTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2594 — Answer an FTP STOR refused for space with RFC 959's 552 text, Exceeded storage allocation

## Goal

An FTP or FTPS upload refused by an `out-of-space` fault rule is answered `552 Exceeded storage allocation`, the text
RFC 959 section 4.2.2 gives code 552, instead of `552 Insufficient storage space` (which is RFC 959's text for 452).

## Context

- Conformance audit, 2026-12-10, item 4 (low). The reply is the constant `UploadOutOfSpace` in
  `Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs` line 39. The size-limit reply
  `UploadTooLarge`, `552 Upload exceeds the size limit` (line 38), is out of scope and stays.
- Upstream curl reads only the code: the live test `UpstreamCurlUploadsToSurlOverFtpTests.Upload_OutOfSpaceFault_ExitsRemoteDiskFullAndWritesNothing`
  pins exit 70 and curl's own `curl: (70) Exceeded storage allocation`, while Surl sends "Insufficient storage
  space". So the change is wire text only and the code 552 stays.
- Unit tests pin the old text and change with it: `FtpStoreExchangeTests.cs` line 31, `FtpTlsTests.cs` line 276,
  `FtpUploadTests.cs` line 227. On 2026-12-10 no `.md`, `.ps1` or conformance file held the text
  (`git grep "Insufficient storage space"`); recheck before editing.
- Stand-in: no store, event or fault behaviour changes; the existing `FaultAppliedEvent` is still published.

## Acceptance criteria

- [x] `FtpCommandResponder.UploadOutOfSpace` is `"552 Exceeded storage allocation"`, and `UploadTooLarge` is unchanged.
- [x] `FtpStoreExchangeTests`, `FtpTlsTests` and `FtpUploadTests` assert `552 Exceeded storage allocation` where they
      asserted the old text, and pass.
- [x] `git grep -n "Insufficient storage space"` finds nothing outside `Tasks/`.
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary -warnaserror` is clean and the library keeps
      100% line and branch coverage; no test needs `TestCategory=Integration`.

## Notes

Only a string constant and three asserted strings changed; no branch or line was added or removed, so coverage cannot have moved (not re-measured). Fast suite: 87 projects, 33326 passed, 0 failed.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. An FTP/FTPS STOR refused by an out-of-space fault is answered 552 Exceeded storage allocation (RFC 959 text); code unchanged
