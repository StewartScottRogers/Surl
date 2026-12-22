---
id: BL-2652
title: Answer PROPFIND with Depth 0 and 1 on the HTTP server under --webdav
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2651]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2652 — Answer PROPFIND with Depth 0 and 1 on the HTTP server under --webdav

## Goal

When WebDAV is on, the HTTP server does the following, over HTTP/1.1, HTTP/2 and HTTP/3:
- hands every RFC 4918 method to `Surl.WebDav`;
- answers `PROPFIND` with `207`;
- answers `OPTIONS` with `DAV: 1` (or what ADR-0213 says) and `Allow`;
- answers each WebDAV method not built yet with `501`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 14. In the repro, `PROPFIND` is answered `501` and the Curl port's `--webdav-list` exits 22. ADR-0213 (BL-2650) is the design, and BL-2651 built the multistatus answer.

The dispatch is built once, here, so that BL-2657 to BL-2660 change only `Surl.WebDav`. The order follows ADR-0201 decision 4: after the login and the fault rules, then routes, then WebDAV, then the content store.

Oracle: specification (ADR-0210). BL-2656 pins the exchange against pinned upstream curl 8.21.0 (`-X PROPFIND -H "Depth: 1"`).

Stand-in: `PROPFIND` reads the shared content store, so a file put over FTP, SFTP, SMB or `put_file` is listed at once.

## Acceptance criteria

- [x] With WebDAV on, `PROPFIND` with `Depth: 0` and with `Depth: 1` is answered `207 Multi-Status`, `Content-Type: application/xml; charset=utf-8`, over each HTTP version (tests).
- [x] `Depth: infinity` is `403` with the `propfind-finite-depth` precondition body, and a missing `Depth` is taken as `infinity`, as section 9.1 says (tests).
- [x] A file added through the content store after start appears in the next `PROPFIND` (a test).
- [x] With WebDAV off, `PROPFIND` and the other WebDAV methods are answered exactly as today (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.
- [x] Every method but `GET`, `HEAD`, `OPTIONS` and `PROPFIND` is judged as a write by the login rule (a test), and `OPTIONS` answers `DAV: 1` with the read-only `Allow` (a test).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; order login, faults, routes, WebDAV, content store; GET, HEAD and PUT stay in the answerer; OPTIONS answers DAV: 1 (1, 2 once LOCK is built) and Allow; every method not yet built is 501; the authentication session must treat every method but GET, HEAD, OPTIONS and PROPFIND as a write. With --webdav off, PROPFIND and the others stay 501 and OPTIONS, DELETE stay 405.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. PROPFIND, OPTIONS and 501 for unbuilt WebDAV methods dispatched to Surl.WebDav over HTTP/1.1, HTTP/2 and HTTP/3
