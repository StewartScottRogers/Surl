---
id: BL-2405
title: Align ADR-0054 and ADR-0198 with SFTP chmod marking a file read-only
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md, Documentation/Planning/Decisions/ADR-0198-a-read-only-file-is-found-by-the-content-store-before-an-upload-and-refused-by-every-protocol.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2405 — Align ADR-0054 and ADR-0198 with SFTP chmod marking a file read-only

## Goal

The ADRs say what the SFTP server does with `SETSTAT` and `FSETSTAT` that carry `PERMISSIONS` (BL-2363), which is mark the file read-only when the owner write bit is absent.

## Context

Code: `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary/SftpSession.Writes.cs:279` and `:336-337` call `store.MarkFileReadOnly(mapping)` when `SftpAttributes.MakesReadOnly` (`SftpAttributes.cs:40`, mode without owner-write bit); `SetStatRefusal` (`:297`) lets `PERMISSIONS` alone through with `--allow-uploads` off, but `ContentStore.MarkFileReadOnly` (`Foundation/Surl.Content.UnitLibrary/ContentStore.cs:970`) then answers `NotPermitted` when uploads are off, so a `chmod 444` with uploads off is refused and one that keeps the owner write bit is `OK`. Test: `SftpSessionTests.Writes.cs:482`.

False statements:
- ADR-0054 Amendment 3 (lines 691-699): "answered `OK` with nothing changed, even with `--allow-uploads` off, since nothing is written". A mode without owner write marks the file read-only and publishes `MadeReadOnly`; with uploads off that case is refused.
- ADR-0054 decision 10 (line 383): "`PERMISSIONS` ... `OP_UNSUPPORTED` `Permissions and owners are not kept`, nothing changed". Only `UIDGID` and `EXTENDED` get that answer (`SftpAttributes.cs:34`).
- ADR-0198 line 174: "SFTP `SETSTAT` with `PERMISSIONS`: `OP_UNSUPPORTED` (both unchanged, so no peer can unmark a file)". Now `OK`, and a peer can mark (never unmark) a file.

Verify the uploads-off answer against `ChangeRefusals` in `SftpSession.Writes.cs` before writing it.

## Acceptance criteria

- [x] ADR-0054 Amendment 3 no longer says `PERMISSIONS` changes nothing; it says a mode without the owner write bit marks the file read-only (`SftpSession.Writes.cs:336`), with the uploads-off answer `ContentStore.MarkFileReadOnly` gives.
- [x] ADR-0054 decision 10 no longer lists `PERMISSIONS` under `OP_UNSUPPORTED`; it points to Amendment 3.
- [x] ADR-0198 line 174 no longer says `PERMISSIONS` is `OP_UNSUPPORTED`; it says what `SftpSession.Writes.cs` answers.
- [x] No other document under Documentation or in `Foundation/Surl.Content.UnitLibrary/CLAUDE.md` and `Protocols/FileTransfer/Surl.Protocol.Ssh.UnitLibrary` contradicts the above (grep `PERMISSIONS`).

## Notes

Documentation only; no behaviour change.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. ADR-0054 decision 10 and Amendment 3 and ADR-0198 now say SFTP chmod without the owner write bit marks the file read-only; uploads off is PERMISSION_DENIED
