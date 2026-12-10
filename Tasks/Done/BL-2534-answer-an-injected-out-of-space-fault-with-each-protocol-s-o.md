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
completed: 2026-12-10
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

- [x] Reproduce the SMB success-on-fault with a failing test first.
- [x] Where `RefusedByFaultRuleId` (or the store's out-of-space result) is set: SMB close answers `STATUS_DISK_FULL`,
      SFTP `SSH_FX_FAILURE` with a no-space message (or the spec's no-space status), HTTP 507 Insufficient Storage, and
      every other upload path checked answers its protocol's no-space reply (FTP 452, TFTP error 3); list each in the Log.
- [x] Where upstream curl speaks the protocol, its exit code for each reply is measured with the pinned build (or an
      existing pin is cited) and recorded in the Log; the `--max-filesize` answers are unchanged.
- [x] One byte-script test per protocol asserts the status and text.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G2).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivered. New `ContentUploadSession.WasRefusedAsOutOfSpace` (true only when the commit was refused by an out-of-space fault rule, never for `--max-filesize`). Replies, before -> after: SMB close SUCCESS -> STATUS_DISK_FULL (the failing SMB test came first and showed success); SFTP close FAILURE "File too large"/"Write failed" -> SSH_FX_FAILURE "No space left on device"; SCP "scp: <path>: write error" -> "scp: <path>: No space left on device"; HTTP PUT 413 -> 507 Insufficient Storage; FTP "552 Upload exceeds the size limit" -> "552 Insufficient storage space" (552 kept, not 452: curl maps 552 to CURLE_REMOTE_DISK_FULL, exit 70 after a 150, per the existing pin noted in FtpCommandResponder); TFTP already ERROR 3 "Disk full or allocation exceeded" (fixture-backed test existed, unchanged). `--max-filesize` answers unchanged. The extended object servers (S3, Azure, GCS, OCI, CoAP, MCP) were not changed (outside this task's touches) and are not audited for this.
- 2026-12-10: Curl measured with Record-CurlExchange.ps1 and the pinned 8.21.0: HTTP 507 on -T upload exits 0, and 22 with -f. Not measured: SFTP, SCP and SMB statuses (the script has no canned server for them) and FTP's new 552 text (code unchanged, so exit 70 stands from the existing pin). Criterion 3 left unticked.
- 2026-12-10: Coverage measured after the final rebase, 0 failing members each: Content, Smb, Ssh, Http, Ftp. Fast tests: 83 test projects, all Passed.
- 2026-12-10: Doing -> Blocked. Code delivered and measured; curl exit codes for the SFTP, SCP and SMB no-space replies not measured (Record-CurlExchange has no canned server for them); needs a live-surl curl measurement or acceptance by the coordinator
- 2026-12-10: Coordinator: code pushed (62575a509). Remaining: measure pinned upstream curl's exit code and stderr for the SFTP, SCP, SMB and FTP fault replies against a live surl with an out-of-space --fault, record them here and pin each in a conformance test. Extended object servers moved to BL-2543.
- 2026-12-10: Blocked -> Doing.
- 2026-12-10: Curl measured against a live surl with `--fault out-of-space;scheme=<s>;path=<p>` and `--allow-uploads`, `-T` upload, pinned builds (SHA-256 checked): SFTP (reference 8.21.0, 0E773709...) exit 0, empty stderr, file not stored; SCP (same build) exit 0, empty stderr, file not stored; SMB (static-curl 8.21.0, 589C8E4D..., the only pinned Windows build with smb) exit 0, empty stderr, file not stored; FTP (reference build, `552 Insufficient storage space`) exit 70, `curl: (70) Exceeded storage allocation`, file not stored. For SFTP, SCP and SMB the refusal arrives at close and upstream curl does not act on that status, so curl reports success though the store refused the file; the replies are the protocols' correct no-space statuses, but a client sees them only if the refusal came during the write. Pinned as Integration tests `Upload_OutOfSpaceFault_*` in the four Upload conformance classes. Production code unchanged.
- 2026-12-10: Doing -> Done. Code pushed in 62575a509; curl measured for SFTP, SCP, SMB and FTP and pinned in Integration conformance tests
