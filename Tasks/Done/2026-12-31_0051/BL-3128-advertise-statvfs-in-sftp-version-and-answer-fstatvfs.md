---
id: BL-3128
title: Advertise statvfs in SFTP VERSION and answer fstatvfs
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3113]
touches: [Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ssh.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3128 — Advertise statvfs in SFTP VERSION and answer fstatvfs

## Goal

SFTP `VERSION` advertises `statvfs@openssh.com` and `fstatvfs@openssh.com` version `2`, and `fstatvfs` is answered.

## Context

ADR-0241 decision 1. BL-3113 answers `statvfs`. The `VERSION` bytes are ADR-0054 decision 5's, pinned in the SSH tests.

## Acceptance criteria

- [x] `VERSION` carries both extension pairs, asserted byte for byte.
- [x] `fstatvfs@openssh.com` on an open handle answers the same `EXTENDED_REPLY` as `statvfs`; an invalid handle is `FAILURE` `Invalid handle`.
- [x] Pinned upstream curl still completes an SFTP download, run as an `Integration` test.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

- `UpstreamCurlTransfersFilesWithSurlOverSftpTests` (49 cases, downloads included) passed against the pinned Windows build.
- No conformance fixture or upstream test case file pins the `VERSION` bytes; only the SSH tests' `SftpTestPackets.Version3` did.
- On a discarded upload handle `fstatvfs` gets the discard's answer (ADR-0054 decision 9).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. SFTP VERSION advertises statvfs and fstatvfs version 2, and fstatvfs is answered
