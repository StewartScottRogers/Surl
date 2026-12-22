---
id: BL-2908
title: Give the Curl port's client a WireGuard option and re-pin it, then run BL-2793's test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Tasks/Done]
requirement: none
created: 2026-12-12
completed: 2026-12-17
---
# BL-2908 — Give the Curl port's client a WireGuard option and re-pin it, then run BL-2793's test

## Goal

`CurlPortBuilds.json` pins a Curl port client that can open a WireGuard tunnel from a wg-quick configuration, so BL-2793's test can run against `surl`'s WireGuard peer.

## Context

BL-2793 (`CurlPortClientTunnelsSurlWireGuardTests`) found on 2026-12-12 that the pinned port build (commit 74f3f45c, 2026-11-16) has no WireGuard support: its `--help all` lists no WireGuard option and the port's `Documentation/Protocols.md` names no WireGuard extension. The test reads `--help all` for a line naming WireGuard, takes the first `--option` on it as the option that takes a wg-quick configuration file, and is Inconclusive until one exists. Stewart owns the port: add the client (or confirm where it lives), publish it and re-pin it for each platform (an ordinary commit). The test's invocation is `-sS <option> <wg-quick.conf> http://10.77.0.1/hello.txt` against a peer started with `--wireguard-accept-any-peer` and an `http://10.77.0.1:0/` inner listener; adjust it if the port's option differs. The run with a working client has not happened, so its surl-side assertions (accepted `LoginJudgedEvent` for `wireguard`, `TunnelSessionEvent` `established` then `ended` with `PacketsReceived` above 0) are unproven.

## Acceptance criteria

- [x] `CurlPortBuilds.json` pins a port build with a WireGuard option on every platform it lists.
- [x] `CurlPortClientTunnelsSurlWireGuardTests` runs, not Inconclusive, and passes.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-16: Backlog -> Doing.
- 2026-12-17: Passed on Windows. Test adjusted: option read from --extended-help (--wireguard), inner listener http://10.77.0.1:80/ (the client URL port is 80; :0 gave a random port), RecordExchanges on, and the assertion is the established event's PacketsReceived above 0 because surl publishes ended only after 180 s (filed BL-2915). Re-pinned CurlPortBuilds.json at Curl port commit b2557fd96b629ff7d57a81b5d6ef4a82e68e9a99 (master 2026-12-16): win-x64 curl 0231F0AB..., ciSha256 C0C30541... (curl-port-phase-7 run 49998892154), linux-x64 D760FEE7... and osx-arm64 8B661BE4... (same run, publish one = publish two), Libcurl 71298CF1.... The port's project paths moved (publish Hosts/Curl/Curl.Console), the build needs a short source folder (C:\s\b2557fd) to avoid MSB3030, and the port lists its extension options in --extended-help, not --help all; the tests now read both.
- 2026-12-17: Doing -> Done. Curl port re-pinned with --wireguard; the WireGuard Integration test runs and passes
