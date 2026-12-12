---
id: BL-2801
title: Prove an HTTP/3 fetch through the MASQUE proxy to Surl's HTTP/3 server in Surl.Api and surl-mcp
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2690, BL-2797]
touches: [Application/Surl.Api.UnitTests/MasqueProxyApiTests.cs, Application/Surl.Mcp.UnitTests/MasqueProxyMcpTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2801 — Prove an HTTP/3 fetch through the MASQUE proxy to Surl's HTTP/3 server in Surl.Api and surl-mcp

## Goal

A test starts `Surl.Api`'s MASQUE proxy in front of a `Surl.Api` HTTP/3 server, and a second test does the same through `surl-mcp`, and an HTTP/3 request is answered through the proxy.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. This is the report's `masque-run-http3-through-a-masque-proxy` twin. The test-side client does CONNECT-UDP framing by hand from RFC 9298 over a QUIC connection to the proxy: if `Surl.Quic` has no client side, write it in the test project from RFC 9000 with the pieces `Surl.Quic` exposes, and say in Notes what was reused; if that is more than one task of work, stop and file a task for a test-only QUIC client rather than widen this one. The asserts are on the proxy's `MasqueTunnelEvent` and on the HTTP/3 server's recorded exchange.

## Acceptance criteria

- [ ] A `Surl.Api` test starts the proxy (`AreExtensionsTurnedOn = true`) and an HTTP/3 server, sends a CONNECT-UDP and an HTTP/3 request through it, and reads the answer (a test).
- [ ] The same through `surl-mcp`'s `start_server` and `get_exchanges` shows the `MasqueTunnelEvent` and the HTTP/3 exchange (a test).
- [ ] The proxy refuses a target outside loopback with `403` and `Proxy-Status` in both (a test each).
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
