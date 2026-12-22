---
id: BL-2650
title: Decide the WebDAV server's design, read-only PROPFIND first, writes and locks after
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0213-the-webdav-server.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md, Documentation/Planning/Decisions/ADR-0002-mirror-the-curl-ports-project-map.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2650 — Decide the WebDAV server's design, read-only PROPFIND first, writes and locks after

## Goal

ADR-0213 designs WebDAV on the HTTP server's served folder, in two steps:
- read-only `PROPFIND` (report item 14), enough for `--webdav-list` and `--webdav-sync`;
- `PUT`, `DELETE`, `MKCOL`, `MOVE`, `COPY`, `PROPPATCH`, `LOCK` and `UNLOCK` (item 25), as the base for CalDAV and CardDAV later.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, items 14 and 25. Waiting on it: `webdav-tools-list-and-sync-a-collection` with its C# and agent twins, and the book's "Protocols to Come" (score 7.60). Today `PROPFIND` is answered `501`, and the recipe uses the Python `dav-server.py`.

Oracle: specification (ADR-0210), RFC 4918. Pinned upstream curl 8.21.0's `--help all` (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, read 2026-12-11) has no `--webdav-list` or `--webdav-sync`; they are the Curl port's. Upstream curl can still send every WebDAV method with `-X`, `-H` and `--data`, `-T`, and BL-2656 and BL-2662 pin those exchanges.

## Acceptance criteria

- [x] `ADR-0213-the-webdav-server.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides the following:
  - placement: `Protocols/Http/Surl.WebDav.UnitLibrary` (multistatus XML with `System.Xml`, method answers), added to ADR-0002 decision 3's table by an amendment;
  - how `HttpRequestAnswerer` hands it every RFC 4918 method, with each not yet built answered `501`;
  - the opt-in option (planning name `--webdav`), and how writes also need `--allow-uploads` and a login, as `PUT` does today.
- [x] Read-only behaviour:
  - the properties served (`resourcetype`, `getcontentlength`, `getlastmodified`, `getetag`, `displayname`, `getcontenttype`);
  - the `Depth` handling (`0`, `1`, and `infinity` refused `403` with `propfind-finite-depth`, RFC 4918 section 9.1);
  - `allprop`, `prop` and `propname`;
  - the ETag rule, shared with `GET`'s;
  - the `DAV:` and `Allow` fields on `OPTIONS`.
- [x] Writes:
  - writes go through the shared content store, so FTP, SFTP and SMB see them;
  - where dead properties and locks live, and whether they reset, snapshot and restore with the content store;
  - the `StoreChangedEvent`s each write publishes;
  - the faults that apply (`out-of-space` gives `507`).
- [x] Surfaces: the `SurlServerOptions` member, `start_server`'s reach, and the `--aihelp` topic.
- [x] `Documentation/Product/Requirements.md` gains the WebDAV row.

## Notes

ADR-0213 decides it: kind A, new horizontal library Surl.WebDav (Protocols/Http), --webdav flag, writes need --webdav plus --allow-uploads plus a login, the webdav store (BL-2786 filed) holds dead properties and locks. Follow-on tasks BL-2651 to BL-2662 carry a Log line each; BL-2656 and BL-2662 are the upstream curl pins, so none is missing.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0213 decides the WebDAV server (Surl.WebDav, --webdav, writes and locks, webdav store); BL-2651 to BL-2662 updated, BL-2786 filed
