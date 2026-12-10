---
id: BL-2534
title: Answer an injected out-of-space fault with each protocol's own no-space reply
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Foundation/Surl.Content.UnitLibrary]
requirement: none
created: 2026-12-10
completed:
---
# BL-2534 — Answer an injected out-of-space fault with each protocol's own no-space reply

## Goal

A test that injects "out of space" on an upload sees the protocol's own no-space failure on every file protocol, never
a success and never a "file too large" answer.

## Context

From the 2026-12-10 stand-in fitness audit (code reading): the fault fires at commit
(`Foundation/Surl.Content.UnitLibrary/ContentUploadSession.cs:236-246`, result `TooLarge`). SMB answers it with
`ClosedUpload(header, "upload discarded")` (`SmbSession.cs:566`), whose default status is `Success`, so the client sees
success and the file is missing; the write path (`:622`) returns `DiskFull` only for `--max-filesize`.
`SmbStoreExchangeTests.cs:36-44` asserts only that nothing is stored. SFTP (`SftpSession.Writes.cs:19,179`) answers it
as "File too large / past --max-filesize"; HTTP reuses the upload-limit refusal (`HttpRequestAnswerer.Uploads.cs:110-116`).
Check every other upload path on the content store (FTP, SCP, TFTP, WebDAV-like PUT, object servers) the same way.

## Acceptance criteria

- [ ] Reproduce the SMB success-on-fault with a failing test first.
- [ ] Where `RefusedByFaultRuleId` (or the store's out-of-space result) is set: SMB close answers `STATUS_DISK_FULL`,
      SFTP `SSH_FX_FAILURE` with a no-space message (or the spec's no-space status), HTTP 507 Insufficient Storage, and
      every other upload path checked answers its protocol's no-space reply (FTP 452, TFTP error 3); list each in the Log.
- [ ] Where upstream curl speaks the protocol, its exit code for each reply is measured with the pinned build (or an
      existing pin is cited) and recorded in the Log; the `--max-filesize` answers are unchanged.
- [ ] One byte-script test per protocol asserts the status and text.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G2).
- 2026-12-10: Backlog -> Doing.
