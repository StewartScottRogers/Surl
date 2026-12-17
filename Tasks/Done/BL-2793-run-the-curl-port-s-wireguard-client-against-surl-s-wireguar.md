---
id: BL-2793
title: Run the Curl port's WireGuard client against Surl's WireGuard peer and assert on the tunnel event
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2713, BL-2908, BL-2915]
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortClientTunnelsSurlWireGuardTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-17
---
# BL-2793 — Run the Curl port's WireGuard client against Surl's WireGuard peer and assert on the tunnel event

## Goal

A live Curl port client establishes a WireGuard tunnel to `surl`, and the test asserts on the tunnel layer's events: the handshake completed and packets were carried.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. ADR-0210 decision 2, kind C, lets the Curl port be an `Integration` client of this server, `CurlPortClientTunnelsSurlWireGuardTests` in `Surl.Conformance.CurlPort.UnitTests`, pinned by SHA-256 in `CurlPortBuilds.json`. The test starts the peer with `--wireguard-private-key` and the client's public key, and an inner `http` listener, runs the port's client with a wg-quick configuration, then asserts only on the instance's `LoginJudgedEvent` (`wireguard`, accepted) and `TunnelSessionEvent` (`established`, then `ended` with `PacketsReceived` above 0). It never asserts on the port's output or on the tunnelled HTTP, which an original server's own tests prove, and the port is never an expected value (ADR-0003). Inconclusive when the pinned port build is absent.

## Acceptance criteria

- [x] `CurlPortClientTunnelsSurlWireGuardTests` is an `Integration` test that starts `surl` with the peer and runs the pinned Curl port client through it (a test).
- [x] It asserts the accepted `LoginJudgedEvent` and a `TunnelSessionEvent` `established` and `ended` with packets received, and nothing the port prints or the tunnelled HTTP bytes (a test).
- [x] It is Inconclusive, not failed, when the pinned port build is absent (a test).
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

The pinned port client (commit 74f3f45c) lists no WireGuard option in --help all. The test finds one by reading it and is Inconclusive until BL-2908 (Stewart: the port gains a WireGuard client and is re-pinned); verified run 2026-12-12: Skipped (Inconclusive). It uses --wireguard-accept-any-peer because the client makes its own key. Criteria 1 and 2 stay unticked until then.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Blocked. Pinned Curl port client has no WireGuard option; test written and Inconclusive until BL-2908 (Stewart: add and re-pin the port's WireGuard client)
- 2026-12-17: Blocked -> Backlog. BL-2908 re-pinned the port with --wireguard; the ended-event criterion waits on BL-2915
- 2026-12-17: BL-2915 made stopping the peer publish the ended event (SurlServer stop now disposes the serving before the recording ends). CurlPortClientTunnelsSurlWireGuardTests asserts established then ended and passed against the pinned port build (1 passed, 0 skipped).
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Verified in the foreground: the test passed against the pinned port build (1 passed, 0 skipped); it asserts the accepted wireguard LoginJudgedEvent and TunnelSessionEvent established and ended with packets received, and nothing the port prints or the tunnelled HTTP. No code change.
- 2026-12-17: Doing -> Done. Verified: test passes against pinned port build; criteria observed
