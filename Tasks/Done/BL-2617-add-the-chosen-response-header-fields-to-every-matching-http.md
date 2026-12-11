---
id: BL-2617
title: Add the chosen response header fields to every matching HTTP answer
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2616]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2617 — Add the chosen response header fields to every matching HTTP answer

## Goal

`HttpProtocolServer` and `Http3ProtocolServer` take a list of extra response fields, each with a path pattern, and add the matching ones to every answer ADR-0209 names, over HTTP/1.1, HTTP/2 and HTTP/3.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 3. The fields involved include `Cache-Status`, `Priority`, `RateLimit`, `RateLimit-Policy`, `Content-Digest`, `Repr-Digest`, and Structured Fields of every type. ADR-0209 (BL-2616) is the design.

Where to start:
- `HttpRequestAnswerer` and `HttpRequestAnswerer.ScriptedResponses.cs`.
- The cookie path, which is the closest model: `HttpProtocolServer` takes `IReadOnlyList<CookieDefinition>` and adds `Set-Cookie`.
- `ProtocolServerRegistrations.cs` composes the server. Do not touch it here; BL-2618 wires the option.

Oracle: upstream curl. BL-2621 pins the result against pinned upstream curl 8.21.0. The unit tests replay requests through the existing fakes and check the answer bytes.

Stand-in: the fields are fixed configuration. There is no store and no event beyond the exchange bytes the recording already holds, as ADR-0209 decides.

## Acceptance criteria

- [x] ResponseHeaderDefinition (pattern and field, ADR-0209 decision 2) and ResponseHeaderHandler, a decorator beside CookieHandler, in `Surl.Protocol.Http.UnitLibrary`: `*`, a literal path and a `/api/*` pattern each matched by a test, the query ignored. Matching fields are appended after the answer's own, in order, a repeated name stays two lines (tests).
- [x] A served file, a scripted route and each refusal kind ADR-0209 names get the matching fields over HTTP/1.1. Tests in the `HttpRequestAnswererTests` partials prove each one.
- [x] The same fields reach an HTTP/2 answer and an HTTP/3 answer, lower-cased as those versions require (tests).
- [x] A request whose path matches no pattern gets an answer byte for byte as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0209 decided: decorator as CookieHandler; appended after existing fields, never replaced; every answer the handler gives (files, routes, 304, 4xx/5xx, HEAD); not pre-parse 400s, fault drops or the proxy.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ResponseHeaderDefinition and ResponseHeaderHandler added; HTTP/1.1, HTTP/2, HTTP/3 tested; Http library 100/100 coverage
