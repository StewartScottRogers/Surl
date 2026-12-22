---
id: BL-2859
title: Hand COPY and MOVE to Surl.WebDav in the HTTP server's dispatch under --webdav
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2658, BL-2855]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/CLAUDE.md, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.WebDav.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.WebDav.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2859 — Hand COPY and MOVE to Surl.WebDav in the HTTP server's dispatch under --webdav

## Goal

With `--webdav`, `COPY` and `MOVE` over HTTP/1.1, HTTP/2 and HTTP/3 reach the answerers BL-2658 builds in `Surl.WebDav`, instead of `501`. `OPTIONS` and every `405` advertise them.

## Context

- BL-2658 (Doing on 2026-12-11) builds `COPY` and `MOVE` in `Protocols/Http/Surl.WebDav.UnitLibrary`, with `Destination`, `Overwrite` and `Depth`, and `201`, `204`, `207`, `412` or `502`. Read its finished task and the library's `CLAUDE.md` for the answerer names and what they take.
- `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.WebDav.cs` lists `COPY` and `MOVE` in `WebDavMethodsNotBuiltYet` (`501`). What to change:
  - remove both from that list, and the list itself if nothing is left in it;
  - add them to `WebDavAllowedMethodsWithUploads` in ADR-0213 decision 2's order;
  - pass the `Destination`, `Overwrite`, `Depth` and `If` fields in the `WebDavRequest`, and the `WebDavState` BL-2855 gives the answerer, so locks and dead properties are honoured.
- These are writes. They need `--allow-uploads` and a login unless `--allow-anonymous`, as `PUT` does (ADR-0213 decision 3), and `IsWrite` in `HttpRequestAnswerer.cs` already counts them as writes.
- `201` and `204` have no body. Reuse the success-by-status path BL-2821 or BL-2858 adds to `WebDavAnswerOf`.
- Stand-in: a `COPY` or `MOVE` changes the shared content store, so FTP, SFTP, SMB and `read_file` see it at once. Each change publishes the content store's `StoreChangedEvent` with the exchange's ID. No new fault.
- `--aihelp`: BL-2661 covers `COPY` and `MOVE` and depends on BL-2658. This task changes no help text.

## Acceptance criteria

- [x] `HttpRequestAnswererTests.WebDav.cs`, over HTTP/1.1:
  - a `COPY` of a file to a new `Destination` is `201`, and the copy is readable by `GET`;
  - `MOVE` removes the source;
  - `Overwrite: F` over an existing destination is `412`;
  - a cross-authority `Destination` is `502`;
  - and one `MOVE` test each over HTTP/2 and HTTP/3 shows the same dispatch serves them.
- [x] Without `--allow-uploads`, or without a login unless `--allow-anonymous`, both are refused as `PUT` is (tests).
- [x] A `MOVE` of a file locked in the shared `WebDavState`, without its token in `If`, is `423`, and the file stays (a test).
- [x] Each write publishes the content store's `StoreChangedEvent` with the exchange's ID (a test).
- [x] The WebDAV paragraph of `Protocols/Http/Surl.Protocol.Http.UnitLibrary/CLAUDE.md` names `COPY` and `MOVE` among the methods the server answers.
- [x] `dotnet build Protocols/Http/Surl.Protocol.Http.UnitTests -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

COPY and MOVE go to Surl.WebDav CopyMoveAnswerer through the MKCOL/DELETE write path; Host field (else authority) is HostField; WebDavState optional. Allow order kept as the code had it (PUT, MKCOL, DELETE, COPY, MOVE, PROPFIND), which differs from ADR-0213 decision 2 text (DELETE before MKCOL). Coverage measured: Surl.Protocol.Http.UnitLibrary 100% line, 100% branch.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. COPY and MOVE answered by Surl.WebDav's CopyMoveAnswerer under --webdav and --allow-uploads over HTTP/1.1, HTTP/2 and HTTP/3; Allow advertises them
