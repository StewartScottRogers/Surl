---
id: BL-2588
title: Answer an empty SFTP upload under an out-of-space fault as ADR-0129 Amendment 4 decides
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2587]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SshContentChannelHandlersTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2588 — Answer an empty SFTP upload under an out-of-space fault as ADR-0129 Amendment 4 decides

## Goal

An SFTP upload that sends no WRITE (an empty file) under a matching `out-of-space` fault rule is answered as
ADR-0129 Amendment 4 (BL-2587) decides, so upstream curl no longer exits 0 with nothing stored.

## Context

- Today the fault plan is asked before a WRITE (`SftpSession.Writes.cs` line 149, `WriteUnlessOutOfSpaceAsync`
  at lines 160-165) and again by the commit at the CLOSE (`CommitFailureAsync`, lines 253-272). curl 8.21.0
  sends no WRITE for an empty file and only logs a failed CLOSE, so the fault goes unseen (BL-2587's Context).
- Read ADR-0129 Amendment 4 first: it names the request the plan is asked at, the status code and message sent,
  and the fate of `SshContentChannelHandlersTests.ForSftp_OutOfSpaceRuleForThisListenerAndNothingWritten_AnswersTheCloseFailureNoSpaceLeftOnDevice`
  (line 133). If it decided to refuse the OPEN, the OPEN path is `OpenForWritingAsync` and `OpenUploadAsync`
  (`SftpSession.Writes.cs` lines 43 and 100).
- If Amendment 4 places part of the change outside `Surl.Protocol.Ssh.UnitLibrary`, BL-2587 filed that part as a
  task this one depends on; do not change another project here.
- The comment at `SftpSession.Writes.cs` line 21 says the out-of-space reply comes "at the commit"; since BL-2544 it
  also comes at the WRITE. Correct it to name every request that now gives that reply (audit item, 2026-12-10).
- Stand-in: the store is the shared content store (`ContentUploadSession`); the fault is the existing
  `FaultKind.OutOfSpace` rule, and the refusal publishes the existing `FaultAppliedEvent` on the instance's event
  stream, once per session (ADR-0129 Amendment 2 item 1). Nothing new to seed or reset.

## Acceptance criteria

- [x] A test in `SshContentChannelHandlersTests` (or `SftpSessionTests.Writes.cs`) plays OPEN for upload then CLOSE
      with no WRITE under an `out-of-space` rule and asserts the reply Amendment 4 names, byte for byte, and what the
      share then holds.
- [x] The same test asserts exactly one `FaultAppliedEvent` is published for the session.
- [x] A test proves an empty upload with no matching rule still stores an empty file and answers `OK`.
- [x] The test at `SshContentChannelHandlersTests.cs` line 133 is changed or kept as Amendment 4 says.
- [x] The comment at `SftpSession.Writes.cs` line 21 names every request whose reply is "No space left on device".
- [x] `dotnet build Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary -warnaserror` is clean and
      `Surl.Protocol.Ssh.UnitLibrary` keeps 100% line and branch coverage, measured; no test needs
      `TestCategory=Integration`.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. An SFTP upload OPEN under an out-of-space fault answers SSH_FX_FAILURE No space left on device (ADR-0129 Amendment 4); empty uploads now see the fault.
