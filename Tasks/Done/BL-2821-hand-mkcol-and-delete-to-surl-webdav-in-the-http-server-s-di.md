---
id: BL-2821
title: Hand MKCOL and DELETE to Surl.WebDav in the HTTP server's dispatch and answer a bodyless success
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2657]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.WebDav.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.WebDav.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2821 — Hand MKCOL and DELETE to Surl.WebDav in the HTTP server's dispatch and answer a bodyless success

## Goal

With `--webdav`, `--allow-uploads` and a login, `MKCOL` and `DELETE` over HTTP/1.1, HTTP/2 and HTTP/3 reach `MkcolAnswerer` and `DeleteAnswerer` instead of the `501` or `405` they get now.

## Context

BL-2657 built `Surl.WebDav`'s `MkcolAnswerer` and `DeleteAnswerer` (ADR-0213 decision 5) and left `HttpRequestAnswerer.WebDav.cs` alone. Remove `MKCOL` and `DELETE` from `WebDavMethodsNotBuiltYet`, add them to `WebDavAllowedMethodsWithUploads` in ADR-0213 decision 2's order, and call the answerers. `WebDavAnswerOf` treats an empty body as a plain error, so `MKCOL`'s `201` and `DELETE`'s `204` (which `Surl.WebDav` answers with no body) need a success path by status. Without `--allow-uploads` both stay `405` with the read-only `Allow`. Read the MKCOL body up to a small cap, or leave it unread, so `415` is answered for a body; a `DELETE` body is discarded. The authentication session must treat `MKCOL` and `DELETE` as writes (ADR-0213 decision 3).

## Acceptance criteria

- [x] `MKCOL` answers `201`, `405`, `409` and `415`, and `DELETE` answers `204`, `207` and `404`, through the HTTP server over HTTP/1.1 (tests), and the same dispatch serves HTTP/2 and HTTP/3.
- [x] Without `--allow-uploads`, or without a login unless `--allow-anonymous`, both methods are refused as `PUT` is (tests).
- [x] Each write publishes the content store's `StoreChangedEvent` with the exchange's ID (test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. MKCOL (201/405/409/415) and DELETE (204/207/404/423) reach Surl.WebDav under --webdav and --allow-uploads on HTTP/1.1, HTTP/2 and HTTP/3; bodyless success answered
