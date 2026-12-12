---
id: BL-2894
title: Share a test-only QUIC and HTTP/3 client so Surl.Api and surl-mcp tests can speak CONNECT-UDP to the MASQUE proxy
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Surl.slnx, Protocols/Http/Surl.Http3.UnitTests/Http3TestQuicClient.cs, Protocols/Http/Surl.Http3.UnitTests/UnitTestQuicClient.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2894 — Share a test-only QUIC and HTTP/3 client so Surl.Api and surl-mcp tests can speak CONNECT-UDP to the MASQUE proxy

## Goal

One test-support project holds the QUIC and HTTP/3 test client, so `Surl.Api.UnitTests`, `Surl.Mcp.UnitTests` and the protocol test projects use the same one instead of each holding a copy.

## Context

BL-2801 needs a test that sends CONNECT-UDP (RFC 9298) to the `masque://` proxy started through `Surl.Api` and `surl-mcp`, then an HTTP/3 request through the tunnel. `Surl.Quic` has only a server side. The only QUIC clients are test classes inside test projects: `Http3TestQuicClient` and `UnitTestQuicClient` in `Protocols/Http/Surl.Http3.UnitTests` (about 32 KB; it replays the Initial datagrams pinned from upstream curl, `Fixtures/h3-client-initial`, over an `InMemoryDatagramFlow`), and copies in `Surl.Quic.UnitTests`, `Surl.Protocol.Http.UnitTests` (`Http3TestClient`) and `Surl.Extended.Protocol.Masque.UnitTests` (`UnitTestMasque`). The Api and Mcp test projects cannot reference another test project's internal classes, and `FakeListenerFactory` (Api tests) already hands a datagram listener's flows to the test, so a shared client can feed it. Decide the project's name and category folder in an ADR (a new category is an ADR; a project beside the libraries it serves may not need one). A test-only project holds no production code, uses MSTest only, and is exempt from AOT as test projects are. Do not widen BL-2801 with this.

## Acceptance criteria

- [x] A test-support project holds the QUIC/HTTP/3 test client (client, recorded-Initial fixture, request/response helpers) and `Surl.Http3.UnitTests` uses it with its tests unchanged and green.
- [x] `Surl.Api.UnitTests` and `Surl.Mcp.UnitTests` reference it, and one test in `Surl.Api.UnitTests` completes a QUIC handshake and an HTTP/3 request against a server started through `FakeListenerFactory` datagram flows.
- [x] The client can run a second QUIC connection inside the first's CONNECT-UDP datagrams (the nested case BL-2801 needs), shown by a test against `MasqueProtocolServer`.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Filed by the BL-2801 lane on 2026-12-12 after finding no QUIC client usable from the Api and Mcp test projects.

## Notes (delivery)

- Project `Surl.Http3.TestClient.UnitTests` in `Protocols/Http/` (ADR-0228). `Surl.Http3.UnitTests`, `Surl.Protocol.Http.UnitTests`, WebTransport and Masque tests reference it instead of linking its source; Api and Mcp tests reference it too.
- `Http3TestQuicClient.Tunnel` and `Serve(..., serverFlow)` let a second QUIC connection run inside CONNECT-UDP datagrams (`MasqueNestedQuicTests`).
- Not migrated: `Surl.Quic.UnitTests`, `CompositionHttp3QuicClient` and the DnsQuery client keep their own code (ADR-0228 "Not moved").

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Surl.Http3.TestClient.UnitTests shares the QUIC/HTTP3 test client; Api test over FakeListenerFactory datagram flows and nested QUIC inside CONNECT-UDP against MasqueProtocolServer (ADR-0228)
