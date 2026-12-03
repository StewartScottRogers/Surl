---
id: BL-2363
title: Answer SFTP SETSTAT for a file with OK so curl -T --preserve-permissions style uploads and case 614 pass
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2363 — Answer SFTP SETSTAT for a file with OK so curl -T --preserve-permissions style uploads and case 614 pass

## Goal

Upstream case 614 passes on win-x64: curl 8.21.0 exits 0 after the SFTP `SETSTAT` it sends for `plainfile.txt`, so the case's data section matches.

## Context

BL-2343 (win-x64 run, 2026-12-03, reference curl 8.21.0) recorded `test614 fail data`: curl exit 21, "Attempt to set SFTP stats for /log/test614.dir/plainfile.txt failed: Operation not supported by SFTP server"; the server log shows `SFTP SETSTAT /log/test614.dir/plainfile.txt -> OP_UNSUPPORTED`. Start in `SftpSession` in `Surl.Protocol.Ssh.UnitLibrary`: answer `SETSTAT` and `FSETSTAT` for an existing file with `SSH_FX_OK` (applying permissions and times where the content store supports them), and keep the read-only refusals of BL-2323. Measure what curl expects with `Record-CurlExchange.ps1`.

## Acceptance criteria

- [x] An SftpSession test with an in-memory store shows SETSTAT on an existing file answered SSH_FX_OK, the exact bytes asserted.
- [x] Case 614 passes in a Windows run and its number is in the win-x64 passing list.

## Notes

PERMISSIONS-only SETSTAT/FSETSTAT now OK; owner-write bit clear marks the file read-only (ContentStore.MarkFileReadOnly; ADR-0054 amendment 3). 614 needed the mark for its listing and the postprocess to make plainfile.txt writable before deleting. Windows run: 614 passes. 613 failed once in that run on the known 1-in-256 libssh2 kex failure (ADR-0062), unrelated.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. SFTP SETSTAT with PERMISSIONS answered OK and marks read-only; case 614 passes on win-x64
