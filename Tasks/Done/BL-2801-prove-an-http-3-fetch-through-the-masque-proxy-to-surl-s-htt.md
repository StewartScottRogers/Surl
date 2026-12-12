---
id: BL-2801
title: Prove an HTTP/3 fetch through the MASQUE proxy to Surl's HTTP/3 server in Surl.Api and surl-mcp
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2690, BL-2797, BL-2894]
touches: [Application/Surl.Api.UnitTests/MasqueProxyApiTests.cs, Application/Surl.Mcp.UnitTests/MasqueProxyMcpTests.cs, Protocols/Http/Surl.Http3.TestClient.UnitTests/Http3MasqueTunnelClient.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2801 — Prove an HTTP/3 fetch through the MASQUE proxy to Surl's HTTP/3 server in Surl.Api and surl-mcp

## Goal

A test starts `Surl.Api`'s MASQUE proxy in front of a `Surl.Api` HTTP/3 server, and a second test does the same through `surl-mcp`, and an HTTP/3 request is answered through the proxy.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. This is the report's `masque-run-http3-through-a-masque-proxy` twin. The test-side client does CONNECT-UDP framing by hand from RFC 9298 over a QUIC connection to the proxy: if `Surl.Quic` has no client side, write it in the test project from RFC 9000 with the pieces `Surl.Quic` exposes, and say in Notes what was reused; if that is more than one task of work, stop and file a task for a test-only QUIC client rather than widen this one. The asserts are on the proxy's `MasqueTunnelEvent` and on the HTTP/3 server's recorded exchange.

## Acceptance criteria

- [x] A `Surl.Api` test starts the proxy (`AreExtensionsTurnedOn = true`) and an HTTP/3 server, sends a CONNECT-UDP and an HTTP/3 request through it, and reads the answer (a test).
- [x] The same through `surl-mcp`'s `start_server` and `get_exchanges` shows the `MasqueTunnelEvent` and the HTTP/3 exchange (a test).
- [x] The proxy refuses a target outside loopback with `403` and `Proxy-Status` in both (a test each).
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Lane finding 2026-12-12: no criterion can be met yet. Surl.Quic has only a server side; the only QUIC/HTTP/3 clients are internal test classes inside other test projects (Http3TestQuicClient in Surl.Http3.UnitTests, copies in the Masque, Http and Quic test projects), unreachable from Surl.Api.UnitTests and Surl.Mcp.UnitTests, and the Api tests so far use a fake listener factory that delivers no datagram flow. A client in each test project is more than one task, so BL-2894 files a shared test-only client (with the nested CONNECT-UDP case). CONNECT-UDP does not need BL-2883 (CONNECT-IP only). Nothing ticked.

Lane 2026-12-12 (BL-2801): MasqueProxyApiTests and MasqueProxyMcpTests start an h3 server on real loopback sockets (the proxy dials its origin over a real UDP flow, which Composition does not seam) and the masque proxy on a fake datagram flow; the new Http3MasqueTunnelClient in Surl.Http3.TestClient.UnitTests runs the nested QUIC+HTTP/3 GET inside CONNECT-UDP, and a CONNECT-UDP to 192.0.2.1:53 is refused 403 with proxy-status destination_ip_prohibited. Asserts: MasqueTunnelEvent opened and closed (refused) on the proxy, the https exchange on the h3 server. The h3 exchange publishes no ExchangeEnded while its connection is open.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Waiting for BL-2894 (a shared test-only QUIC/HTTP/3 client the Api and Mcp test projects can use); no Api or Mcp test can speak QUIC today
- 2026-12-12: Blocked -> Doing. BL-2894 landed: Surl.Http3.TestClient.UnitTests gives Api and Mcp tests a QUIC/HTTP/3 client with nested CONNECT-UDP
- 2026-12-12: Doing -> Done. Api and Mcp tests prove the nested HTTP/3 GET through CONNECT-UDP, both instances' events, and the 403 refusal
