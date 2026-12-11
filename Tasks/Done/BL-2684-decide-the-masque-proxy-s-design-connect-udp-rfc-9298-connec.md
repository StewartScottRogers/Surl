---
id: BL-2684
title: Decide the MASQUE proxy's design (CONNECT-UDP RFC 9298, CONNECT-IP RFC 9484)
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2622]
touches: [Documentation/Planning/Decisions/ADR-0216-the-masque-proxy.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2684 — Decide the MASQUE proxy's design (CONNECT-UDP RFC 9298, CONNECT-IP RFC 9484)

## Goal

ADR-0216 designs `Surl.Extended.Protocol.Masque`, an HTTP/3 proxy that answers extended CONNECT with `:protocol` `connect-udp` (and `connect-ip`), so that an HTTP/3 client can reach a `surl` HTTP/3 server through it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. Waiting on it: `masque-run-http3-through-a-masque-proxy`, with its C# twin (the proxy as a `Surl.Api` listener in front of a `Surl.Api` HTTP/3 server) and its agent twin (today a Python proxy in front of a `surl-mcp` HTTP/3 server).

Oracle: specification (ADR-0210):
- RFC 9298 (CONNECT-UDP, its URI template, and the context ID 0 payload);
- RFC 9297 (HTTP Datagrams and the Capsule Protocol);
- RFC 9484 (CONNECT-IP);
- RFC 9220 and RFC 9114 for extended CONNECT on HTTP/3.

Pinned upstream curl 8.21.0's reference build (`UpstreamCurlBuilds.json`, SHA-256 0E773709...8778; `--help all` read 2026-12-11) has `--proxy-http3`, which is HTTP/3 to an HTTPS proxy for a CONNECT tunnel, not MASQUE. The static 8.21.0 build lists no `proxy-HTTP3` feature. So upstream curl cannot drive CONNECT-UDP, and this is a new kind of listener under ADR-0210.

What exists:
- `Surl.Http3`'s `IHttp3ExtendedConnectHandler` and `Http3ExtendedConnectSession` (WebTransport uses them);
- `IOriginConnector`, which is TCP only.

## Acceptance criteria

- [x] `ADR-0216-the-masque-proxy.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the listen scheme and default port (an extended scheme, off under `SURL_EXTENSIONS=0`);
  - the folder (`Protocols/Proxy/`);
  - the URI template served;
  - the login (Proxy-Authorization, as the HTTP proxy's accounts);
  - the allowed targets (loopback unless listed, as `--proxy-allow-origin`).
- [x] The ADR decides the outbound UDP seam: a new interface in `Surl.Protocol.Abstractions` with an in-memory fake, implemented by `Surl.Networking`, so the proxy constructs no `UdpClient`.
- [x] The ADR states CONNECT-IP's scope for a stand-in, for example UDP-in-IP payloads relayed through the same seam, with others answered with ICMP or dropped, and why.
- [x] Stand-in: what the event stream shows per tunnel, which faults apply (delay or drop of datagrams), and the Curl port as an `Integration` client, which ADR-0210 decision 2 answers: yes for a kind C server, asserting the tunnel on the event stream only, never the tunnelled http (name the class `CurlPortClientRunsHttp3ThroughSurlMasqueTests`).
- [x] The ADR names the `SurlServerOptions` reach (a listen URL, plus any member), `start_server`'s reach and the `masque` `--aihelp` topic, and `Documentation/Product/Requirements.md` gains the row.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0210 decided: the Curl port may be an Integration client of the MASQUE proxy (kind C), tunnel only; criterion adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0216 decides the MASQUE proxy (kind C, Protocols/Proxy, UDP seam, CONNECT-IP scope); dependents adjusted, seven tasks filed
