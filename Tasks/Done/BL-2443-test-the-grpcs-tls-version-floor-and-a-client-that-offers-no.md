---
id: BL-2443
title: Test the grpcs TLS version floor and a client that offers no ALPN
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitTests, Documentation/Conformance/Extended/Grpc.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2443 — Test the grpcs TLS version floor and a client that offers no ALPN

## Goal

Grpc:HTTP2-Security-2's TLS 1.2 floor and no-ALPN halves are proved by tests, or the row drops them.

## Context

`Documentation/Conformance/Extended/Grpc.md` row Grpc:HTTP2-Security-2 says `grpcs` offers ALPN exactly `h2` and admits "the TLS 1.2 or 1.3 floor and serving a client that offers no ALPN are not asserted by any test". RFC 9113 section 9.2 requires TLS 1.2 or later for HTTP/2. Find where the listener TLS (ADR-0010, `Foundation/Surl.Networking.UnitLibrary`) sets enabled protocols and what it does with a client offering no ALPN; add tests in `Foundation/Surl.Networking.UnitTests` (beside `TlsApplicationProtocolsTests.cs`) pinning the `grpcs` row of the protocol floor and the no-ALPN outcome, then cite them. If the behaviour is shared by every implicit-TLS scheme, a test of the shared rule with a `grpcs` row is enough.

Found by the matrix-assertion audit of 2026-12-05; the row now names this gap instead of claiming it. Rules: add tests only and change no production code. If the new test fails, leave it out, change neither code nor row, and file a task naming the failure. Every expected value comes from the protocol's specification and the ADRs; a Curl-port live test is never proof (ADR-0083).

## Acceptance criteria

- [x] Tests of the `grpcs` TLS version floor and of a client offering no ALPN exist, pass, and are cited in Grpc:HTTP2-Security-2, which no longer says they are unasserted.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Added grpcs TLS floor and no-ALPN tests; Grpc:HTTP2-Security-2 cites them (32453 fast tests passed)
