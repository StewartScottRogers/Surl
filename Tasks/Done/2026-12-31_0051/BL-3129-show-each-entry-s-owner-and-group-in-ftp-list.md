---
id: BL-3129
title: Show each entry's owner and group in FTP LIST
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3111]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3129 — Show each entry's owner and group in FTP LIST

## Goal

FTP `LIST` shows an entry's non-zero owner or group ID in place of `surl`.

## Context

ADR-0241 decision 2; BL-3111 is the store. `FtpListingFormat.cs`.

## Acceptance criteria

- [x] A file and a directory with a set owner and group list both in decimal; an ID of 0 lists as `surl`.
- [x] An entry never set lists byte for byte as before; `MLSD`, `MLST` and `NLST` are unchanged.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass and `Measure-CodeQuality.ps1` reports no failing member for each library touched.

## Notes

- `LongLine` writes each non-zero ID in decimal; the single-file listing's entry now carries the owner and group from the file's status. Verified by new FtpListingTests; coverage measured 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. FTP LIST shows an entry's non-zero owner and group IDs in decimal in place of surl
