---
id: BL-3115
title: Answer SFTP SYMLINK and READLINK with the content store's links
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3112]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpReply.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpAttributes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Writes.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpSessionTests.Links.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SftpTestPackets.cs, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Links.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.LooseningOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.LooseningOptions.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3115 — Answer SFTP SYMLINK and READLINK with the content store's links

## Goal

`SYMLINK`, `READLINK` and `LSTAT` work on the content store's links, so `curl -Q "ln ..."` and `"symlink ..."` can exit 0.

## Context

Part of BL-3090; ADR-0242 decides; BL-3112 is the store. curl sends the two paths in the order given: a link at the
second pointing to the first (ADR-0054, Context table). Today `SYMLINK` is `OP_UNSUPPORTED` and `READLINK` is
`FAILURE` `Not a symbolic link`.

## Acceptance criteria

- [x] `SftpSessionTests.Links` creates a link with curl's argument order and downloads the target's bytes through it.
- [x] `READLINK` answers only the virtual target, and `LSTAT`, `STAT` and `READDIR` report links as ADR-0242 says.
- [x] With the option off, or without `--allow-uploads`, each request answers as ADR-0242 says and nothing is created.
- [x] `REMOVE` and `RENAME` of a link act as ADR-0242 says.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

The link requests are in `SftpSession.Links.cs`; the content store judges and follows every link. Proved live: the pinned curl build
exits 0 for `ln` and `symlink` with `--allow-peer-links --allow-uploads` and lists `l.txt -> /a.txt`. The conformance rows that
expect 21 give no `--allow-peer-links`, so they are unchanged. The help and manual texts that said no server makes a link were updated.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. SFTP SYMLINK, READLINK and LSTAT work on the content store's links; pinned curl's ln and symlink exit 0 with --allow-peer-links and --allow-uploads.
