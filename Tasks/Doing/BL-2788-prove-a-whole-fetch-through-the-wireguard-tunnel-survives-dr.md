---
id: BL-2788
title: Prove a whole fetch through the WireGuard tunnel survives dropped and delayed datagrams
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2711]
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests/WireGuardLossyFetchTests.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2788 — Prove a whole fetch through the WireGuard tunnel survives dropped and delayed datagrams

## Goal

A whole HTTP fetch through the WireGuard tunnel completes when the peer's `drop` and `delay` faults drop and delay transport datagrams, because the tunnel TCP retransmits.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. ADR-0219 decision 6 names the faults: `drop` drops each matching transport data datagram in either direction and `delay` delays it on the injected clock. BL-2710 built the retransmission; this proves it end to end with the library's own initiator, the in-memory listener and a manual `TimeProvider`, with no network.

## Acceptance criteria

- [ ] A fetch of a 100 KB file completes byte for byte with every fifth datagram dropped (a test).
- [ ] A fetch completes with each datagram delayed by 300 ms of the manual clock, and the exchange's recorded timings show the delay (a test).
- [ ] A `refuse-login` rule makes the initiation unanswered and publishes a refused `LoginJudgedEvent` with `IsRefusedByFault` (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
