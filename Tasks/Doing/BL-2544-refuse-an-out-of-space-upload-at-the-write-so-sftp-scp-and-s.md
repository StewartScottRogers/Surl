---
id: BL-2544
title: Refuse an out-of-space upload at the write so SFTP, SCP and SMB clients see it
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests, Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2544 — Refuse an out-of-space upload at the write so SFTP, SCP and SMB clients see it

## Goal

A test that injects "out of space" on an SFTP, SCP or SMB upload sees pinned upstream curl fail, as FTP already does,
instead of exiting 0 with the file silently missing.

## Context

BL-2534 (2026-12-10) gave each protocol its own no-space reply, but the out-of-space fault fires only at commit
(`ContentUploadSession`, `WasRefusedAsOutOfSpace`), so the refusal arrives on close. Measured with pinned curl 8.21.0
against a live surl (BL-2534 Log; conformance tests `Upload_OutOfSpaceFault_*`): SFTP exit 0, SCP exit 0, SMB
(static-curl 8.21.0) exit 0, all with empty stderr and nothing stored; FTP exit 70 `curl: (70) Exceeded storage
allocation`. curl does not act on a close-time status for SFTP, SCP or SMB, but it does fail on a write-time refusal,
which is how the `--max-filesize` path already answers. The fault rule decides "out of space" at commit; for these three
protocols it must be decided at (or before) the write that crosses it — for example by asking the store at the first
write, or at open, whether the fault rule refuses this upload.

## Acceptance criteria

- [ ] The out-of-space fault can refuse an upload before or during its first write (design recorded in the Log, and in an
      ADR amendment if the fault model's text says "at commit").
- [ ] SFTP answers the refused WRITE (or OPEN) with `SSH_FX_FAILURE` "No space left on device"; SCP answers the copy with
      its no-space error; SMB answers the WRITE (or CREATE) with `STATUS_DISK_FULL`; byte-script tests for each.
- [ ] Pinned upstream curl, against a live surl with the fault, now exits non-zero for SFTP, SCP and SMB; the three
      `Upload_OutOfSpaceFault_*` conformance tests are updated to pin the new exit code and stderr, measured, not guessed.
- [ ] FTP, HTTP, TFTP and every `--max-filesize` answer are unchanged.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from BL-2534's curl measurements.
- 2026-12-10: Backlog -> Doing.
