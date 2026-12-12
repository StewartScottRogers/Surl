---
id: BL-2858
title: Hand LOCK, UNLOCK and PROPPATCH to Surl.WebDav in the HTTP server's dispatch under --webdav
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2855]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/CLAUDE.md, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.WebDav.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.WebDav.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2858 — Hand LOCK, UNLOCK and PROPPATCH to Surl.WebDav in the HTTP server's dispatch under --webdav

## Goal

With `--webdav`, `LOCK`, `UNLOCK` and `PROPPATCH` over HTTP/1.1, HTTP/2 and HTTP/3 reach `LockAnswerer`, `UnlockAnswerer` and `ProppatchAnswerer`, instead of the `501` they get now. `OPTIONS` and every `405` then advertise them, and the `DAV` field claims class 2.

## Context

- `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.WebDav.cs` lists `PROPPATCH`, `LOCK` and `UNLOCK` in `WebDavMethodsNotBuiltYet`, which answers `501`. `DavComplianceClasses` is `"1"`, with a comment saying no lock is built. `WebDavAllowedMethods` and `WebDavAllowedMethodsWithUploads` are the `Allow` lists.
- BL-2659 and BL-2660 (Done) built the answerers in `Surl.WebDav`, documented in `Protocols/Http/Surl.WebDav.UnitLibrary/CLAUDE.md`:
  - `LockAnswerer.AnswerAsync`: `200` or `201` with `Lock-Token`, `423`, refresh by `If`;
  - `UnlockAnswerer.Answer`: `204`, `409`, `403`, `400`;
  - `ProppatchAnswerer.Answer`: always `207`, or `400`, `404` or `413`.

  Each takes the `WebDavState` that BL-2855 gives `HttpRequestAnswerer`. Build `WebDavRequest` with the `If`, `Lock-Token` and `Timeout` fields, and read the body as `AnswerPropfindAsync` does (1 MiB cap plus one byte, so `413` can be told).
- What to change:
  - remove the three methods from `WebDavMethodsNotBuiltYet`;
  - add them to both `Allow` lists in ADR-0213 decision 2's order;
  - set `DavComplianceClasses` to `"1, 2"`. RFC 4918 section 18.2 says class 2 means `LOCK` is supported; read it verbatim and quote it in `## Notes`.
- These are writes. Without `--allow-uploads`, or without a login unless `--allow-anonymous`, they are refused as `PUT` is (ADR-0213 decision 3). `IsWrite` in `HttpRequestAnswerer.cs` already counts every method except `GET`, `HEAD`, `OPTIONS` and `PROPFIND` as a write. Keep it that way, and add a test that proves it for these three methods.
- `WebDavAnswerOf` treats an empty body as a plain error. `UNLOCK`'s `204` has no body, so it needs a success path by status. BL-2821 needs the same for `MKCOL` and `DELETE`: whichever lands second reuses the first one's helper. The two tasks touch the same files, so they never run together.
- Stand-in: `LOCK`, `UNLOCK` and `PROPPATCH` change the `webdav` store. Its `StoreChangedEvent`s are BL-2786's. With BL-2857 the state is the instance's shared one. No new fault.
- `--aihelp`: BL-2661 writes the prose and examples for these methods and now depends on this task. This task changes no help text. Its `Allow` and `DAV` changes are not in `--aihelp`.

## Acceptance criteria

- [x] `HttpRequestAnswererTests.WebDav.cs`, over HTTP/1.1:
  - `LOCK` answers `200` with `Lock-Token` and a `lockdiscovery` body, then a second exclusive `LOCK` is `423`;
  - `UNLOCK` with the token is `204`, and with a wrong token `409`;
  - `PROPPATCH` sets a property that the next `PROPFIND` lists.
- [x] The same dispatch serves HTTP/2 and HTTP/3: one test each for `LOCK`.
- [x] Without `--allow-uploads`, or without a login unless `--allow-anonymous`, all three are refused as `PUT` is. `OPTIONS` then lists the read-only `Allow` (tests).
- [x] With `--allow-uploads`, `OPTIONS` answers `Allow` with the three methods in ADR-0213 decision 2's order and `DAV: 1, 2`. A method still unbuilt (`COPY`, `MOVE` until BL-2859) is still `501` (tests).
- [x] The WebDAV paragraph of `Protocols/Http/Surl.Protocol.Http.UnitLibrary/CLAUDE.md` names the methods the server now answers and the `DAV` value it sends.
- [x] `dotnet build Protocols/Http/Surl.Protocol.Http.UnitTests -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

- RFC 4918 section 18.2 (read verbatim): "A class 2 compliant resource MUST meet all class 1 requirements and support the LOCK method, ... Class 2 compliant resources MUST return, at minimum, the values '1' and '2' in the DAV header on all responses to the OPTIONS method."
- LOCK, UNLOCK and PROPPATCH take the MKCOL/DELETE write path of HttpRequestAnswerer.WebDav.cs (405 with the read-only Allow without --allow-uploads). They need a WebDavState: with none (until BL-2857 composes one) they stay 501 and are not advertised. DAV: 1, 2 is sent only under --allow-uploads with a state, as ADR-0213 decision 2 has it; otherwise DAV: 1.
- A LOCK's 200 and 201 carry a body, so WebDavStatusOf now knows their reason phrases.
- Measured: Surl.Protocol.Http.UnitLibrary 100% line, 100% branch.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. LOCK, UNLOCK and PROPPATCH reach Surl.WebDav under --webdav (HTTP/1.1, HTTP/2, HTTP/3); OPTIONS lists them and sends DAV: 1, 2 under --allow-uploads
