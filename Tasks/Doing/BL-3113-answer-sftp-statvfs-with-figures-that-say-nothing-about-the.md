---
id: BL-3113
title: Answer SFTP statvfs with figures that say nothing about the host
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3108]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Statvfs.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpRequest.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Statvfs.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpTestPackets.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3113 — Answer SFTP statvfs with figures that say nothing about the host

## Goal

`SSH_FXP_EXTENDED statvfs@openssh.com` is answered with ADR-0241's figures, so `curl -Q "statvfs /"` can exit 0.

## Context

Part of BL-3090. `SftpSession.AnswerUnsupported` refuses every `EXTENDED`. Put the answer in `SftpSession.Statvfs.cs`;
the reply is `SSH_FXP_EXTENDED_REPLY` (201) with the eleven 64-bit fields of OpenSSH's `PROTOCOL` file. Stores: none
written; the existing per-command fault rules apply.

## Acceptance criteria

- [ ] `SftpSessionTests.Statvfs` asserts the exact reply bytes for an existing path.
- [ ] A missing, hidden or forbidden path and a malformed request are answered as ADR-0241 says.
- [ ] Any other extension is still `OP_UNSUPPORTED` `Extension not supported`.
- [ ] No test or code path reads the host's disk figures.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
