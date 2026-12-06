---
id: BL-2406
title: Align the FTP CLAUDE.md refused-upload discard bounds with the code
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2406 — Align the FTP CLAUDE.md refused-upload discard bounds with the code

## Goal

The FTP project's CLAUDE.md states the bounds on the discard of a refused upload that the code uses.

## Context

`Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/CLAUDE.md:73` says the data connection is read and discarded "until the client half-closes, goes quiet for 2 s or 30 s pass". `DataConnectionUploadStream.cs:38` and `:44` set `RefusedUploadDiscardLimit` to 60 s and `RefusedUploadIdleLimit` to 10 s (BL-2395, ADR-0052 Amendment 4). The CLAUDE.md also cites only "Amendments 1 and 3".

## Acceptance criteria

- [x] `Surl.Protocol.Ftp.UnitLibrary/CLAUDE.md` no longer says "2 s or 30 s"; it says 10 s idle or 60 s in all, which `DataConnectionUploadStream.cs:38,44` set.
- [x] It cites ADR-0052 Amendment 4 beside Amendments 1 and 3.
- [x] The two constants are named or the figures are stated once, so a later change has one place to fix.

## Notes

Documentation only.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. FTP CLAUDE.md states the refused-upload discard bounds (10 s idle, 60 s in all) and cites ADR-0052 Amendments 1, 3 and 4
