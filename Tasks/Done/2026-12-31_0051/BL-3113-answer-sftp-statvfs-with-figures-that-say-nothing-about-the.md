---
id: BL-3113
title: Answer SFTP statvfs with figures that say nothing about the host
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3108]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Statvfs.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpRequest.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Statvfs.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpTestPackets.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpPacketType.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Writes.cs, Foundation/Surl.Content.UnitLibrary/ContentStore.cs, Foundation/Surl.Content.UnitTests/ContentStoreTests.PermitsWrites.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs, Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3113 — Answer SFTP statvfs with figures that say nothing about the host

## Goal

`SSH_FXP_EXTENDED statvfs@openssh.com` is answered with ADR-0241's figures, so `curl -Q "statvfs /"` can exit 0.

## Context

Part of BL-3090. `SftpSession.AnswerUnsupported` refuses every `EXTENDED`. Put the answer in `SftpSession.Statvfs.cs`;
the reply is `SSH_FXP_EXTENDED_REPLY` (201) with the eleven 64-bit fields of OpenSSH's `PROTOCOL` file. Stores: none
written; the existing per-command fault rules apply.

## Acceptance criteria

- [x] `SftpSessionTests.Statvfs` asserts the exact reply bytes for an existing path.
- [x] A missing, hidden or forbidden path and a malformed request are answered as ADR-0241 says.
- [x] Any other extension is still `OP_UNSUPPORTED` `Extension not supported`.
- [x] No test or code path reads the host's disk figures.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `ContentStore.PermitsWrites` is now public: `f_flag`'s read-only bit needs it. Fault rules keep no path for `EXTENDED` (ADR-0135).
- Measured with the pinned reference curl 8.21.0 against a loopback `surl`: `-D` shows `statvfs:` and the eleven ADR-0241 figures, `f_flag` 3 without `--allow-uploads` and 2 with; `/missing` exits 21.
- The `statvfs /` row moved from the refused to the accepted conformance rows (CI runs them); the other rows stay BL-3118's.
- Coverage: no failing member in the Ssh and Content libraries. Fast suite: 42325 passed, 13 skipped.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. surl answers SFTP statvfs with ADR-0241's fixed figures, so curl's -Q statvfs exits 0.
