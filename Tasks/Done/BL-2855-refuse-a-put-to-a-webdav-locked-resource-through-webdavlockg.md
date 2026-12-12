---
id: BL-2855
title: Refuse a PUT to a WebDAV-locked resource through WebDavLockGuard in the HTTP server
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2660]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.Uploads.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.WebDav.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpProtocolServer.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3ProtocolServer.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3ApplicationProtocol.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.WebDavLocks.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2855 — Refuse a PUT to a WebDAV-locked resource through WebDavLockGuard in the HTTP server

## Goal

With `--webdav` and a WebDAV lock state given to the HTTP server, a `PUT` to a locked resource is refused before the content store is written:
- `423 Locked` with the `lock-token-submitted` body when `If` does not submit the token;
- `412` when `If` has a list for the resource and none of its lists holds;
- `400` for a malformed `If`.

The same `PUT` with `If: (<token>)` stores the file as today.

## Context

- BL-2660 (Done) built `WebDavLockGuard.RefusalOf(WebDavRequest, WebDavWriteKind, string? currentETag)` in `Protocols/Http/Surl.WebDav.UnitLibrary`. `DeleteAnswerer`, `MkcolAnswerer` and `ProppatchAnswerer` call it. `PUT` stays in the HTTP server's own answerer (ADR-0213 decision 2): `AnswerPutAsync` in `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.Uploads.cs`. It never calls the guard, so a `PUT` overwrites a locked file. The library's `CLAUDE.md` says "the HTTP server calls it for `PUT`", which is not yet true.
- How the HTTP server holds WebDAV today: `HttpRequestAnswerer` takes an optional `PropfindAnswerer? webDav`, null when `--webdav` is off. `HttpProtocolServer.WebDav` and `Http3ProtocolServer.WebDav` (init properties) pass it through. So do `Http3ApplicationProtocol` and `AnswerWebDavAsync` in `HttpRequestAnswerer.WebDav.cs` (BL-2652, BL-2653). Nothing hands the HTTP server a `WebDavState`. `Surl.Composition`'s `WebDavComposition.Compose` builds `new PropfindAnswerer(contentStore)` with no state.
- What to build:
  - add an optional `WebDavState? webDavState` to `HttpRequestAnswerer`, and a `WebDavState? WebDavState { get; init; }` to `HttpProtocolServer` and `Http3ProtocolServer`, passed through `Http3ApplicationProtocol`;
  - when both `webDav` and the state are set, `AnswerPutAsync` builds a `WebDavRequest` with the request path, caller and `If` field, and calls `new WebDavLockGuard(state).RefusalOf(…)` before `OpenUploadAsync`;
  - the write kind is `ChangesResource` over an existing file and `AddsMember` for a new one, and `currentETag` is the existing file's `StrongETag()`;
  - turn a refusal into the HTTP answer with the existing `WebDavAnswerOf`. Give `WebDavStatusOf` the reason phrase `Locked` for `423`, because `ErrorReasonPhrases` has no 423 entry today;
  - a refused `PUT` leaves its body unread, as `UploadNotOpened` does.
- Out of scope:
  - composing one `WebDavState` per instance in `Surl.Composition` and sharing it with `PROPFIND` and `LOCK` (BL-2786 registers the store);
  - handing `LOCK`, `UNLOCK` and `PROPPATCH` to `Surl.WebDav` in the dispatch (still `WebDavMethodsNotBuiltYet`);
  - BL-2821's `MKCOL` and `DELETE`.

  Until those land, the guard is reachable only in-process, through the server properties. That is enough for these tests: they make a lock with `state.Locks.TryGrant`.
- Stand-in: no new store, event or fault. A refused `PUT` publishes no `StoreChangedEvent`, because nothing is written. A test makes the lock through the shared `WebDavState` and sees the refusal on the exchange.
- Oracle: RFC 4918 sections 7.4, 7.5, 9.7 and 10.4 (ADR-0210, specification). No upstream curl bytes are pinned here. BL-2662 pins curl's locked `PUT`.

## Acceptance criteria

- [x] Tests in the new `Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.WebDavLocks.cs` cover a `PUT` to a file locked in the given `WebDavState`. Without `If` it is `423 Locked` with the `lock-token-submitted` XML body naming the locked href. With `If: (<token>)` it is `204` and the file holds the new bytes.
- [x] A `PUT` with an `If` naming an unknown token is `412`, and one with a malformed `If` is `400`. The stored file is unchanged in all three refusals (tests).
- [x] A `PUT` of a new file into a folder locked with `Depth: infinity` is `423` without the folder's token and `201` with it (tests).
- [x] Without `--webdav`, or without a state, a `PUT` behaves exactly as before, and the existing `HttpRequestAnswererTests.Uploads.cs` and `HttpRequestAnswererTests.PutConditions.cs` tests pass unchanged.
- [x] A refused `PUT` publishes no `StoreChangedEvent` (a test).
- [x] `dotnet build Protocols/Http/Surl.Protocol.Http.UnitTests -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage, measured with `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary`.

## Notes

Guard wired in `HttpRequestAnswerer.WebDav.cs` (`RefuseLockedPutAsync`), called from `AnswerPutAsync` before `OpenUploadAsync`; `WebDavState` init property on both servers, passed through Http3ApplicationProtocol. RFC 4918 sections 7.4, 7.5, 10.4 read from rfc-editor.org. Measure-CodeQuality on Surl.Protocol.Http.UnitLibrary: 0 failing members (line and branch thresholds 100%).

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2857 composes the one shared WebDavState and hands it to the property this task adds; BL-2858 and BL-2859 use the state this task gives HttpRequestAnswerer.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A PUT to a WebDAV-locked resource is 423 Locked (412 or 400 for a failing or malformed If) through WebDavLockGuard on HTTP/1.x, HTTP/2 and HTTP/3; with the token in If it is stored
