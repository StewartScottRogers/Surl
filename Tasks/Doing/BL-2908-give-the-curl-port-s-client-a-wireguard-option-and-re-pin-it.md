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
completed:
---
# BL-2908 — Give the Curl port's client a WireGuard option and re-pin it, then run BL-2793's test

## Goal

`CurlPortBuilds.json` pins a Curl port client that can open a WireGuard tunnel from a wg-quick configuration, so BL-2793's test can run against `surl`'s WireGuard peer.

## Context

BL-2793 (`CurlPortClientTunnelsSurlWireGuardTests`) found on 2026-12-12 that the pinned port build (commit 74f3f45c, 2026-11-16) has no WireGuard support: its `--help all` lists no WireGuard option and the port's `Documentation/Protocols.md` names no WireGuard extension. The test reads `--help all` for a line naming WireGuard, takes the first `--option` on it as the option that takes a wg-quick configuration file, and is Inconclusive until one exists. Stewart owns the port: add the client (or confirm where it lives), publish it and re-pin it for each platform (an ordinary commit). The test's invocation is `-sS <option> <wg-quick.conf> http://10.77.0.1/hello.txt` against a peer started with `--wireguard-accept-any-peer` and an `http://10.77.0.1:0/` inner listener; adjust it if the port's option differs. The run with a working client has not happened, so its surl-side assertions (accepted `LoginJudgedEvent` for `wireguard`, `TunnelSessionEvent` `established` then `ended` with `PacketsReceived` above 0) are unproven.

## Acceptance criteria

- [ ] `CurlPortBuilds.json` pins a port build with a WireGuard option on every platform it lists.
- [ ] `CurlPortClientTunnelsSurlWireGuardTests` runs, not Inconclusive, and passes.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-16: Backlog -> Doing.
