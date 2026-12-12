---
id: BL-2662
title: Pin pinned upstream curl's WebDAV write and lock requests against surl --webdav
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2656, BL-2658, BL-2659, BL-2660, BL-2786, BL-2821, BL-2855, BL-2858, BL-2859]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlWritesAWebDavFolderOnSurlTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2662 — Pin pinned upstream curl's WebDAV write and lock requests against surl --webdav

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 driving a sync both ways against `surl --webdav --allow-uploads`, with each answer as RFC 4918 says. The requests:
- `MKCOL`;
- `PUT` (`-T`);
- `COPY` and `MOVE` with `Destination`;
- `PROPPATCH`;
- `LOCK`, a locked `PUT` refused `423`, and the same `PUT` with `If` succeeding;
- `UNLOCK`;
- `DELETE`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 25.

Oracle: the answers are judged by RFC 4918 (ADR-0210, ADR-0213). The requests are upstream curl's. The reference win-x64 build in `UpstreamCurlBuilds.json` (SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `-X`, `-H`, `-T` and `--data`. Record each with `Record-CurlExchange.ps1` first. Never use the Curl port.

## Acceptance criteria

- [x] `UpstreamCurlWritesAWebDavFolderOnSurlTests` holds one `[TestCategory("Integration")]` case per request above, each passing with the pinned build present.
- [x] Each case checks curl's exit code and the status, and that the content store holds what the sequence should leave, read back with the store's read operation.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Found 2026-12-11 on origin/factory/phase-1 (87a98e788): `HttpRequestAnswerer.WebDav.cs` still answers MKCOL, DELETE, PROPPATCH, COPY, MOVE, LOCK and UNLOCK with 501 ("not built yet", `WebDavMethodsNotBuiltYet`), and OPTIONS still says `Allow: OPTIONS, GET, HEAD, PUT, PROPFIND`. The libraries (BL-2657..2660, BL-2856) are done but the HTTP dispatch is not wired: BL-2821 (MKCOL, DELETE), BL-2855 (locked PUT 423), BL-2858 (LOCK, UNLOCK, PROPPATCH) and BL-2859 (COPY, MOVE) are in Backlog. Pinned curl cannot be measured against `surl --webdav` for these requests until they land, so they are added to depends-on.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; depends also on BL-2786.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Blocked. surl --webdav still answers MKCOL, DELETE, PROPPATCH, COPY, MOVE, LOCK, UNLOCK with 501: waiting on dispatch tasks BL-2821, BL-2855, BL-2858, BL-2859
- 2026-12-12: Blocked -> Doing. BL-2821, BL-2855, BL-2857, BL-2858 and BL-2859 landed: surl --webdav now serves every write and lock method
- 2026-12-12: Doing -> Done. pinned upstream curl 8.21.0 writes and locks a WebDAV folder on surl --webdav --allow-uploads: 20 Integration cases pass, no surl bug found
