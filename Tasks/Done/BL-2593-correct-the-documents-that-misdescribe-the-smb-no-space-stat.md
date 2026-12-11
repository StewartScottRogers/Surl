---
id: BL-2593
title: Correct the documents that misdescribe the SMB no-space status and ADR-0080's case 614 chmod answer
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0129-what-the-content-store-publishes-and-how-it-runs-out-of-space.md, Documentation/Planning/Decisions/ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md, Foundation/Surl.Content.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary/SmbStatus.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSmbTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2593 — Correct the documents that misdescribe the SMB no-space status and ADR-0080's case 614 chmod answer

## Goal

Every document and comment that describes Surl's SMB out-of-space reply names the DOS-class status the wire sends,
and ADR-0080 no longer says case 614's `chmod 444` is answered `OP_UNSUPPORTED`. No behaviour changes.

## Context

Conformance audit of the file-transfer servers, 2026-12-10, items 2 (minor) and 4 (low), merged into one docs task
because their files do not overlap other work; the FTP 552 wording from item 4 is BL-2594 (it changes wire bytes)
and the `SftpSession.Writes.cs` line 21 comment is BL-2588 (it edits that file).

- **SMB.** The out-of-space reply is `SmbStatus.DiskFull`, `0x00270003`, DOS class ERRHRD (`0x03`), code
  ERRdiskfull (`0x27`) (`Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary/SmbStatus.cs` line 36). That is right
  because upstream curl never sets the NT-status flag (`SMB_FLAGS2_32BIT_STATUS`), so the server answers DOS error
  codes. Three places call it `STATUS_DISK_FULL` (the NT status `0xC000007F`), which the wire never carries:
  - ADR-0129 Amendment 2, item 3 ("SMB `STATUS_DISK_FULL` (the close after a refused SMB write answers
    `STATUS_DISK_FULL` again)");
  - `Foundation/Surl.Content.UnitLibrary/CLAUDE.md` line 123 ("SMB `STATUS_DISK_FULL`");
  - the comment above `Upload_OutOfSpaceFault_Exits25AndStoresNothing` (line 243) in
    `Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSmbTests.cs`.
  The XML summary of `SmbStatus.DiskFull` (line 35) says only "a write past `--max-filesize`"; it is also the reply
  to a write or close refused by an `out-of-space` fault rule (ADR-0129 Amendment 2).
- **ADR-0080.** Line 723, in the Consequences of the BL-2340 amendment, says case 614's `chmod 444` is answered
  `OP_UNSUPPORTED` (ADR-0054 decision 10). ADR-0054 Amendment 3 (BL-2363, 2026-12-03) changed `SETSTAT PERMISSIONS`
  to `OK`. ADR convention here is not a silent edit: ADR-0080 lists each later change as an `**Amended:**` header
  line, and ADR-0054 keeps the first decision beside the new one ("first decided `OP_UNSUPPORTED`").

## Acceptance criteria

- [x] ADR-0129 Amendment 2 item 3 names the SMB reply as DOS-class `ERRHRD/ERRdiskfull` (`0x00270003`) for both the
      refused write and the following close, says why it is not the NT status (curl does not set the NT-status flag),
      and carries a dated note "(corrected in BL-2593; it read `STATUS_DISK_FULL`)".
- [x] `Foundation/Surl.Content.UnitLibrary/CLAUDE.md` names the SMB reply as `ERRHRD/ERRdiskfull` and contains no
      `STATUS_DISK_FULL`.
- [x] The comment on `Upload_OutOfSpaceFault_Exits25AndStoresNothing` names `ERRHRD/ERRdiskfull`; the test code is
      unchanged.
- [x] The `<summary>` of `SmbStatus.DiskFull` says it answers a write past `--max-filesize` and a write or close
      refused by an `out-of-space` fault rule; the constant's value is unchanged.
- [x] ADR-0080 line 723 keeps its text with an inline note that ADR-0054 Amendment 3 (BL-2363) answers `chmod 444`
      `OK`, and its header gains `- **Amended:** <date> in BL-2593, the BL-2340 amendment's Consequences (case 614's
      chmod is answered OK since ADR-0054 Amendment 3).`
- [x] `git grep -n "STATUS_DISK_FULL\|0xC000007F"` finds it only under `Tasks/` and in ADR-0129's correction note, and
      `dotnet build Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary -warnaserror` is clean.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. SMB no-space reply documented as DOS-class ERRHRD/ERRdiskfull (0x00270003); ADR-0080 case 614 note says chmod is answered OK since ADR-0054 Amendment 3
