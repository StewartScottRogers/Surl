---
id: BL-2587
title: Decide in an ADR-0129 amendment how SFTP answers an empty-file upload under an out-of-space fault
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0129-what-the-content-store-publishes-and-how-it-runs-out-of-space.md]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2587 — Decide in an ADR-0129 amendment how SFTP answers an empty-file upload under an out-of-space fault

## Goal

ADR-0129 gains Amendment 4, which decides what Surl's SFTP server answers when upstream curl uploads an empty
file while an `out-of-space` fault rule matches, so the upload no longer succeeds silently with nothing stored.

## Context

Conformance audit of the file-transfer servers against pinned upstream curl 8.21.0, 2026-12-10. Severity: major.

- ADR-0129 Amendment 2 (BL-2544) made SFTP ask the fault rules before a WRITE:
  `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs` line 149 calls
  `WriteUnlessOutOfSpaceAsync` (lines 160-165), which calls `ContentUploadSession.RefuseIfOutOfSpaceAsync`.
- The auditor reports, from curl 8.21.0's source, that curl sends no WRITE for an empty file
  (`sftp_upload_init` sets the size only when `infilesize > 0`). So the plan is asked only at the CLOSE, whose
  commit answers `SSH_FX_FAILURE` "No space left on device" (`CommitFailureAsync`, `SftpSession.Writes.cs`
  lines 253-272). curl only logs a CLOSE failure (`ssh_state_sftp_close` uses `infof`), so it exits 0 and nothing
  is stored. The fault is invisible to the test that set it.
- `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests/SshContentChannelHandlersTests.cs` line 133,
  `ForSftp_OutOfSpaceRuleForThisListenerAndNothingWritten_AnswersTheCloseFailureNoSpaceLeftOnDevice`, pins that
  CLOSE reply.
- The two options the audit names:
  1. **Refuse the OPEN** of a new file (the OPEN that creates or truncates for an upload) when an `out-of-space`
     rule matches, by asking `RefuseIfOutOfSpaceAsync` at the OPEN. A full disk can refuse creating a file.
  2. **Store the empty file**, as a real full disk usually does, since an empty file needs no data blocks. Note
     this needs the commit to skip the plan for a session with no bytes, which is `Surl.Content.UnitLibrary`
     behaviour shared by every server, not SFTP's alone.
- Decide by the standing rules (root `CLAUDE.md`, "Decisions"; ADR-0003): measure pinned upstream curl 8.21.0
  against each option before deciding, with `Record-CurlExchange.ps1` (extend it if it cannot play an SFTP server)
  or with `PinnedUpstreamCurl` against a local Surl build. Weigh the stand-in rule: a test that sets an
  `out-of-space` fault should see it. The Curl port is not consulted.
- BL-2588 builds the decision and BL-2589 pins it with a live conformance test; BL-2590 measures the SMB twin.

## Acceptance criteria

- [x] `Documentation/Planning/Decisions/ADR-0129-what-the-content-store-publishes-and-how-it-runs-out-of-space.md`
      has a section `## Amendment 4 (<date>, BL-2587)`, marked "Decided by Claude under Stewart's delegation", that
      chooses one answer for an empty SFTP upload under an `out-of-space` rule and says why the other was rejected.
- [x] The amendment states the measured result of pinned upstream curl 8.21.0 for the chosen answer: the exit code,
      the stderr line and whether the file is stored, naming the build (path or SHA-256 from
      `UpstreamCurlBuilds.json`) and the tool used.
- [x] The amendment names the request Surl asks the fault plan at (OPEN, CLOSE or none) and the exact SFTP status
      code and message sent, and what becomes of the CLOSE reply pinned by
      `SshContentChannelHandlersTests.ForSftp_OutOfSpaceRuleForThisListenerAndNothingWritten_AnswersTheCloseFailureNoSpaceLeftOnDevice`.
- [x] The amendment names the files the change lands in. If any lies outside `Surl.Protocol.Ssh.UnitLibrary`
      (for example `Surl.Content.UnitLibrary`), a task for that part is filed and added to BL-2588's `depends-on`.
- [x] The amendment says whether an empty SCP upload is affected (SCP asks at the open, Amendment 2 item 2) and
      cites no output of the Curl port as evidence.

## Notes

Decided: refuse the OPEN (option 1). Measured with pinned curl 8.21.0: asked at CLOSE exit 0; at OPEN exit 79 'Upload failed: Operation failed (4/-31)'. Empty SCP exit 25 unchanged. For BL-2588/BL-2589: the live test Upload_OutOfSpaceFault_Exits79AndStoresNothing (non-empty) changes its stderr line to the OPEN one; remove the dead CommitFailureAsync no-space branch and WriteUnlessOutOfSpaceAsync question.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. ADR-0129 Amendment 4 decides SFTP refuses the OPEN of an upload under an out-of-space rule, measured with pinned curl 8.21.0
