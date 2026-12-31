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
completed:
---
# BL-3128 — Advertise statvfs in SFTP VERSION and answer fstatvfs

## Goal

SFTP `VERSION` advertises `statvfs@openssh.com` and `fstatvfs@openssh.com` version `2`, and `fstatvfs` is answered.

## Context

ADR-0241 decision 1. BL-3113 answers `statvfs`. The `VERSION` bytes are ADR-0054 decision 5's, pinned in the SSH tests.

## Acceptance criteria

- [ ] `VERSION` carries both extension pairs, asserted byte for byte.
- [ ] `fstatvfs@openssh.com` on an open handle answers the same `EXTENDED_REPLY` as `statvfs`; an invalid handle is `FAILURE` `Invalid handle`.
- [ ] Pinned upstream curl still completes an SFTP download, run as an `Integration` test.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
