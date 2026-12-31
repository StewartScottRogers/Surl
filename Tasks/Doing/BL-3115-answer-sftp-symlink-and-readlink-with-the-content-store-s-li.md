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
completed:
---
# BL-3115 — Answer SFTP SYMLINK and READLINK with the content store's links

## Goal

`SYMLINK`, `READLINK` and `LSTAT` work on the content store's links, so `curl -Q "ln ..."` and `"symlink ..."` can exit 0.

## Context

Part of BL-3090; ADR-0242 decides; BL-3112 is the store. curl sends the two paths in the order given: a link at the
second pointing to the first (ADR-0054, Context table). Today `SYMLINK` is `OP_UNSUPPORTED` and `READLINK` is
`FAILURE` `Not a symbolic link`.

## Acceptance criteria

- [ ] `SftpSessionTests.Links` creates a link with curl's argument order and downloads the target's bytes through it.
- [ ] `READLINK` answers only the virtual target, and `LSTAT`, `STAT` and `READDIR` report links as ADR-0242 says.
- [ ] With the option off, or without `--allow-uploads`, each request answers as ADR-0242 says and nothing is created.
- [ ] `REMOVE` and `RENAME` of a link act as ADR-0242 says.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ssh.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
