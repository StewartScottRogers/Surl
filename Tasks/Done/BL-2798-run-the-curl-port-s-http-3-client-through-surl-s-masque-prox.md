---
id: BL-2798
title: Run the Curl port's HTTP/3 client through Surl's MASQUE proxy and assert on the tunnel event
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2690, BL-2795, BL-2914]
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortClientRunsHttp3ThroughSurlMasqueTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-17
---
# BL-2798 — Run the Curl port's HTTP/3 client through Surl's MASQUE proxy and assert on the tunnel event

## Goal

A live Curl port client runs HTTP/3 through `surl`'s MASQUE proxy, and the test asserts on the tunnel layer's event only.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. ADR-0210 decision 2 answers yes for a kind C server: `CurlPortClientRunsHttp3ThroughSurlMasqueTests` in `Surl.Conformance.CurlPort.UnitTests` is an `Integration` test with the port pinned by SHA-256 in `CurlPortBuilds.json`. It starts `surl` with `masque://` and an HTTP/3 server and runs the port's proxy option for MASQUE (read the port's `--help all` first and say in Notes which option it is). It asserts `MasqueTunnelEvent` `opened` and `closed` with datagrams counted, and never the tunnelled HTTP bytes or what the port prints.

## Acceptance criteria

- [x] The test is an `Integration` test that starts `surl` with the proxy and an HTTP/3 server and runs the pinned Curl port client through the proxy (a test).
- [x] It asserts a `MasqueTunnelEvent` `opened` of kind `connect-udp` and a `closed` with `DatagramsFromClient` above 0, and nothing the port prints (a test).
- [x] It is Inconclusive, not failed, when the pinned port build is absent or the port has no MASQUE option (a test).
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

The pinned port client (commit 74f3f45c) has no MASQUE option: its --help all lists only --proxy-http3 (HTTP/3 to an HTTPS proxy, ordinary CONNECT). The test finds a MASQUE option by reading --help all and is Inconclusive until one exists; verified run 2026-12-12: Skipped (Inconclusive). Superseded 2026-12-17: the port's option is `--masque <uri-template>`, listed by `--extended-help` (not `--help all`) at the pinned commit b2557fd96b. The test now runs and passes against it; criteria 1 and 2 observed in the foreground run.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Pinned Curl port client has no MASQUE option (BL-2879, Stewart); test written, Inconclusive until then
- 2026-12-17: Blocked -> Backlog. the port has --masque now; surl's proxy must also answer over TCP (BL-2914)
- 2026-12-17: BL-2914 landed the HTTP/1.1 Upgrade on masque://'s TCP listener (RFC 9298 section 3.3). CurlPortClientRunsHttp3ThroughSurlMasqueTests, run in the foreground against the pinned port build b2557fd96b, now runs (not Inconclusive) and passes: a connect-udp tunnel opened and closed with datagrams counted from the client.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Doing -> Done. Curl port client (--masque) runs HTTP/3 through surl masque://; connect-udp opened and closed event asserted
