---
id: BL-3114
title: Answer SFTP chown and chgrp with the content store's owners
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3111]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpAttributes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Ownership.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpTestPackets.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpRequest.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpHandle.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs, Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3114 — Answer SFTP chown and chgrp with the content store's owners

## Goal

`SETSTAT` and `FSETSTAT` with `UIDGID` change the content store's owner and group, and `ATTRS` report them.

## Context

Part of BL-3090; ADR-0241 decides; BL-3111 is the store. curl sends `STAT` then `SETSTAT UIDGID` for `chown` and `chgrp`
(ADR-0054, Context). Today: `OP_UNSUPPORTED` `Permissions and owners are not kept`. Code in `SftpSession.Writes.cs` and
`SftpAttributes.cs`.

## Acceptance criteria

- [x] `SftpSessionTests.Ownership` shows `SETSTAT UIDGID` answered `OK` and a following `STAT` and `longname` reporting the values as ADR-0241 says.
- [x] `FSETSTAT UIDGID` works on a handle as ADR-0241 says.
- [x] Without `--allow-uploads` it is `PERMISSION_DENIED`, a missing path is `NO_SUCH_FILE`, and nothing changes.
- [x] `EXTENDED` attributes stay `OP_UNSUPPORTED`, and a combined request stays all or nothing.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- UIDGID is applied last, after size, time and the read-only mark, so a refused combined request changes no owner.
- Live rows: `chown 1000` and `chgrp 1000` moved from exit 21 to exit 0 (and to exit 21 with uploads off) in the Surl and Curl port SFTP tests; 48 and 21 passed with the pinned builds.
- `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary`: 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. SFTP chown and chgrp set the content store's owner and group, and ATTRS and longname report them
