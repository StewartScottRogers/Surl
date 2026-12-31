---
id: BL-3110
title: Answer FTP SITE CHMOD with the content store's read-only mark
priority: Low
assignee: Claude
pipeline: protocol
depends-on: [BL-3108]
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/FtpCommandResponder.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary/CLAUDE.md, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpSiteChmodTests.cs, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests/FtpFileManagementTests.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3110 — Answer FTP SITE CHMOD with the content store's read-only mark

## Goal

`SITE CHMOD` is answered as ADR-0241 says, so `curl -Q "SITE CHMOD 644 a.txt"` can exit 0.

## Context

Part of BL-3090. `FtpCommandResponder.AnswerSite` answers `504` to every form. Use `ContentStore.MarkFileReadOnly`, as
`SftpSession.Writes.cs`'s `MarkReadOnly` does (ADR-0198). Request bytes: ADR-0052 row 26. Shared content store; the
store publishes the change with the exchange's ID; the existing per-command fault rules apply; a test resets the mark
with the content store.

## Acceptance criteria

- [x] `FtpSiteChmodTests` covers each mode and refusal ADR-0241 names, with its exact reply line.
- [x] A mode without the owner write bit makes a following `STOR` to the file be refused, and publishes a `StoreChangedEvent`.
- [x] Without `--allow-uploads` the reply is what ADR-0241 says and nothing is marked.
- [x] Every other `SITE` word answers as ADR-0241 says.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary` reports no failing member, `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `AnswerSite` answers `CHMOD`; every other word stays 504 (ADR-0241 decision 5 follow-ups).
- Fixed on the way: `ContentStore.MarkFileReadOnly` published `MadeReadOnly` without the exchange's ID.
- Outside `touches`, needed to keep the tests green: `ContentStore.cs`, the `quote-file-management` fixture (recorded again
  with the reference build) and the two `Quote_SiteChmod` conformance tests, which pass with pinned curl (0 with
  `--allow-uploads`, 21 without).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. FTP SITE CHMOD marks a file read-only, so curl -Q exits 0 with --allow-uploads
