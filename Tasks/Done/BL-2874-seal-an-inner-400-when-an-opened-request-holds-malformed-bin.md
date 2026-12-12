---
id: BL-2874
title: Seal an inner 400 when an opened request holds malformed Binary HTTP (RFC 9458 section 5.2)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2679]
touches: [Protocols/Http/Surl.ObliviousHttp.UnitLibrary, Protocols/Http/Surl.ObliviousHttp.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.Oblivious.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/ObliviousGatewayTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2874 — Seal an inner 400 when an opened request holds malformed Binary HTTP (RFC 9458 section 5.2)

## Goal

A request that opens (HPKE succeeds) but holds Binary HTTP that does not decode is answered with an encapsulated `400`, not a plain one, as RFC 9458 section 5.2 says ("Errors detected by the Oblivious Gateway Resource after successfully removing encapsulation ... MUST be sent in an Encapsulated Response").

## Context

BL-2679 follows ADR-0215 decision 3 and answers it as a plain `400`, because `OhttpGatewayKey.OpenRequest` returns no `ResponseSealer` for `MalformedBinaryHttp` or `TooLarge` (`Failed(...)` in `Surl.ObliviousHttp.UnitLibrary/OhttpGatewayKey.cs`). The RFC text read on 2026-12-12 puts both after removal of the encapsulation. Amend ADR-0215 decision 3 in the same change.

## Acceptance criteria

- [x] `OpenRequest` gives a `ResponseSealer` when HPKE opened but the Binary HTTP did not decode or went past `BinaryHttpLimits` (a test in `OhttpGatewayKeyTests`).
- [x] The HTTP server answers such a request with outer `200` `message/ohttp-res` holding an encapsulated `400` (malformed) or `413` (too large), and no `ObliviousRequestEvent` (tests in `ObliviousGatewayTests`).
- [x] ADR-0215 decision 3 says so.
- [x] `dotnet build -warnaserror` is clean and both libraries stay at 100% line and branch coverage.

## Notes

RFC 9458 section 5.2 (rfc-editor.org text, read 2026-12-12): "Errors detected by the Oblivious Gateway Resource after successfully removing encapsulation and errors detected by the Target Resource MUST be sent in an Encapsulated Response. This might be because the Encapsulated Request is malformed ... can generate a response with an appropriate error status code (such as 400 (Bad Request) ...). This response is encapsulated in the same way as a successful response." Followed: OpenRequest gives the sealer for MalformedBinaryHttp and TooLarge (Binary HTTP limits); the gateway answers outer 200 message/ohttp-res holding sealed 400 "bad request" or 413 "content too large", no ObliviousRequestEvent. The pre-HPKE TooLarge (byte limit) stays plain 413 and has no sealer. Coverage measured: Surl.ObliviousHttp.UnitLibrary 100/100, Surl.Protocol.Http.UnitLibrary 100/100 (line/branch). Removed the answerer branch for unopened TooLarge (unreachable: capped capture answers 413 first).

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A request that opens but holds malformed or oversized Binary HTTP is answered with an outer 200 message/ohttp-res holding a sealed 400 or 413 (RFC 9458 section 5.2)
