---
id: BL-2784
title: Pin pinned upstream curl's requests against the OHTTP gateway and relay
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2680, BL-2681]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlOhttpTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2784 — Pin pinned upstream curl's requests against the OHTTP gateway and relay

## Goal

An Integration test shows pinned upstream curl 8.21.0 completing the two exchanges a client has with an OHTTP gateway and relay.

## Context

Source: ADR-0215 decisions 2, 4 and 9 (Surly book item 5). Oracle: ADR-0003 and ADR-0210 decision 2. Upstream curl cannot encapsulate, so the test seals a request with `Surl.ObliviousHttp` and hands the bytes over with `--data-binary @file`. Measure with `Record-CurlExchange.ps1` before pinning any byte. Never the Curl port.

## Acceptance criteria

- [x] The request bytes of `curl -o keys.bin <gateway path>` and of `curl -H 'Content-Type: message/ohttp-req' --data-binary @request.bin <relay path>` are recorded from the pinned build and written into the ADR-0215 Notes or the test.
- [x] `UpstreamCurlOhttpTests` shows curl exit 0, the key configuration bytes, and a sealed answer that opens to the inner `200` through a relay in front of a gateway; Inconclusive when the pinned build is absent.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Recorded 2026-12-12 with pinned curl 8.21.0 (SHA-256 0E773709...8778) through `Record-CurlExchange.ps1`; bytes are in `Conformance/Surl.Conformance.UnitTests/Fixtures/README.md` (Oblivious HTTP section) and the three `ohttp-*` fixture folders: `GET /gateway` and `GET /.well-known/ohttp-gateway` (Host, `User-Agent: curl/8.21.0`, `Accept: */*`), and `POST /relay` with `Content-Type: message/ohttp-req` and `Content-Length`. `UpstreamCurlOhttpTests` pins them live and as replays; the relay forwards none of curl's `User-Agent` or `Accept: */*` (RFC 9458 section 6.2), a gateway answer for an unknown key id is a plain 422 passed through, another media type is 415.

## Log

- 2026-12-11: Created.
- 2026-12-12: Coordinator added BL-2681 to depends-on: the gateway and relay are only reachable through `surl` once BL-2681 adds --ohttp-gateway and --ohttp-relay.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Pinned curl 8.21.0's GET of the OHTTP key configuration and POST of message/ohttp-req to the relay, live and replayed
