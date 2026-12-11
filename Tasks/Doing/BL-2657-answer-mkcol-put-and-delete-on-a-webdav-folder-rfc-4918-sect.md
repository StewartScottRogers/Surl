---
id: BL-2657
title: Answer MKCOL, PUT and DELETE on a WebDAV folder (RFC 4918 sections 9.3, 9.6 and 9.7)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2652]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2657 — Answer MKCOL, PUT and DELETE on a WebDAV folder (RFC 4918 sections 9.3, 9.6 and 9.7)

## Goal

With WebDAV on, `--allow-uploads` and a login:
- `MKCOL` creates a folder in the shared content store;
- `PUT` into a missing parent is `409`;
- `DELETE` removes a file or a whole folder.

Each write publishes the content store's change event.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 25 (writable WebDAV, growing item 14). ADR-0213 (BL-2650) is the design. BL-2652 made the HTTP server hand every WebDAV method to `Surl.WebDav`, so only this library changes.

Writes go through `ContentStore`, so FTP, SFTP, SMB and the hosts see them. The fault plan applies: `out-of-space` is `507 Insufficient Storage`, and a read-only file (ADR-0198) is refused as `PUT` refuses it today.

Oracle: specification (ADR-0210).
- RFC 4918 section 9.3 (`MKCOL`: `201`; `405` when it exists; `409` with no parent; `415` with a body).
- Section 9.6 (`DELETE` of a collection, with `207` for partial failure).
- Section 9.7 (`PUT` and its parent rule).

## Acceptance criteria

- [ ] `MKCOL` answers `201`, `405`, `409` and `415` in the section 9.3 cases (tests).
- [ ] `DELETE` of a folder removes every member, and a member that cannot be removed gives a `207` naming it (tests).
- [ ] `PUT` into a missing parent is `409`, and otherwise it behaves as today's `PUT` (tests).
- [ ] An `out-of-space` fault gives `507`, and each successful write publishes the content store's `StoreChangedEvent` (tests).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; writes need --webdav, --allow-uploads and a login; DELETE of a folder is a loop in Surl.WebDav (the store gets no recursive delete); PUT stays in the answerer with only the lock hook added.
- 2026-12-11: Backlog -> Doing.
