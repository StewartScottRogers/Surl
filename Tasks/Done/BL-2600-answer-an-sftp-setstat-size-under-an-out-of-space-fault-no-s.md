---
id: BL-2600
title: Answer an SFTP SETSTAT SIZE under an out-of-space fault No space left on device again
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2588]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SshContentChannelHandlersTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-11
---
# BL-2600 — Answer an SFTP SETSTAT SIZE under an out-of-space fault No space left on device again

## Goal

An SFTP SETSTAT that changes a file's size on a listener with an `out-of-space` rule is answered `SSH_FX_FAILURE` "No space left on device" again, as ADR-0129 Amendment 4 item 3 says, and a unit test pins it.

## Context

BL-2588 moved the SFTP out-of-space refusal to the OPEN (ADR-0129 Amendment 4) and removed the no-space branch of `CommitFailureAsync` in `SftpSession.Writes.cs` to keep 100% branch coverage. A SETSTAT SIZE under an out-of-space rule reached that branch, so it now answers "Write failed". Amendment 4 item 3 says that path "still meets the refusal at the commit and is not changed", so the code no longer does what the ADR says. No test covered the SETSTAT case.

Decided by Claude under Stewart's delegation, 2026-12-10: restore the reply rather than amend the ADR. A test asking the server to grow a file on a full disk should see the no-space answer, the same one an upload gets.

Start at `CommitFailureAsync` and the SETSTAT handling in `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs`, and the tests in `SshContentChannelHandlersTests.cs`.

## Acceptance criteria

- [x] A SETSTAT with the SIZE attribute on a listener whose `out-of-space` rule matches the path is answered `SSH_FX_FAILURE` with the message "No space left on device", and the file's size is unchanged.
- [x] A unit test in `Surl.Protocol.Ssh.UnitTests` pins that reply, and a second test pins that the same SETSTAT with no matching rule succeeds.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports 100% line and 100% branch coverage, with no member over complexity 10 or CRAP 30.
- [x] ADR-0129 Amendment 4 item 3 is true of the code as it stands; if the wording needs a correction, it gets an amendment note, not a silent edit.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. An SFTP SETSTAT SIZE under an out-of-space fault answers No space left on device again and leaves the file alone
