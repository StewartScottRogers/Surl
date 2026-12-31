---
id: BL-3114
title: Answer SFTP chown and chgrp with the content store's owners
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3111]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpAttributes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Ownership.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpTestPackets.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3114 — Answer SFTP chown and chgrp with the content store's owners

## Goal

`SETSTAT` and `FSETSTAT` with `UIDGID` change the content store's owner and group, and `ATTRS` report them.

## Context

Part of BL-3090; ADR-0241 decides; BL-3111 is the store. curl sends `STAT` then `SETSTAT UIDGID` for `chown` and `chgrp`
(ADR-0054, Context). Today: `OP_UNSUPPORTED` `Permissions and owners are not kept`. Code in `SftpSession.Writes.cs` and
`SftpAttributes.cs`.

## Acceptance criteria

- [ ] `SftpSessionTests.Ownership` shows `SETSTAT UIDGID` answered `OK` and a following `STAT` and `longname` reporting the values as ADR-0241 says.
- [ ] `FSETSTAT UIDGID` works on a handle as ADR-0241 says.
- [ ] Without `--allow-uploads` it is `PERMISSION_DENIED`, a missing path is `NO_SUCH_FILE`, and nothing changes.
- [ ] `EXTENDED` attributes stay `OP_UNSUPPORTED`, and a combined request stays all or nothing.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
