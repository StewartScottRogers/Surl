---
id: BL-2914
title: Serve the masque:// proxy over HTTP/1.1 Upgrade on TCP as well as HTTP/3 on UDP, so the Curl port's --masque client can use it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortClientRunsHttp3ThroughSurlMasqueTests.cs]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2914 — Serve the masque:// proxy over HTTP/1.1 Upgrade on TCP as well as HTTP/3 on UDP, so the Curl port's --masque client can use it

## Goal

A MASQUE client that reaches its proxy over TCP with an HTTP/1.1 Upgrade (RFC 9298 section 3.3) can open a connect-udp tunnel through a surl masque:// listener.

## Context

BL-2879 re-pinned the Curl port at b2557fd96b. Its --masque <uri-template> (Options line of --extended-help) connects to the proxy over TCP and upgrades with HTTP/1.1 (Upgrade: connect-udp). surl's masque:// listener (MasqueProtocolServer, ADR-0216) serves only HTTP/3 over QUIC on UDP, so the client exits 7 'Failed to connect' and CurlPortClientRunsHttp3ThroughSurlMasqueTests ends Inconclusive. Measured 2026-12-17 with template https://127.0.0.1:<port>/.well-known/masque/udp/{target_host}/{target_port}/. Needs a TCP listener beside the UDP one (ADR-0216 amendment), the connect-udp and connect-ip upgrade, and the same MasqueTunnelEvent events. The port's own client behaviour is never an expected value (ADR-0083); the spec is RFC 9298.

## Acceptance criteria

- [x] A masque:// listener accepts an HTTP/1.1 Upgrade: connect-udp request on TCP and answers 101, with unit tests replaying bytes written from RFC 9298.
- [x] It publishes MasqueTunnelEvent opened and closed as the HTTP/3 path does.
- [x] CurlPortClientRunsHttp3ThroughSurlMasqueTests runs, not Inconclusive, and passes.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Done in the Masque library as MasqueUpgradeProtocolServer (a second masque registration; masque joined TlsSchemes so TCP is TLS from the first byte and shares the UDP port) over Http1MasqueTunnelStream. ADR-0216 amendment 1. Measured: the port sends an absolute-form request target (GET https://host:port/path), which RFC 9112 3.2.2 requires accepting; handled. Library coverage 100% line, 100% branch, worst CRAP 9.
- 2026-12-17: Doing -> Done. masque:// now serves connect-udp and connect-ip over an HTTP/1.1 Upgrade on TCP; the Curl port's --masque test passes
