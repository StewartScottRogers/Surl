---
id: BL-2710
title: Retransmit and honour windows in Surl.TunnelIp's TCP (RFC 9293, RFC 6298)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2709]
touches: [Protocols/Proxy/Surl.TunnelIp.UnitLibrary, Protocols/Proxy/Surl.TunnelIp.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2710 — Retransmit and honour windows in Surl.TunnelIp's TCP (RFC 9293, RFC 6298)

## Goal

`Surl.TunnelIp`'s TCP does the following:
- retransmits unacknowledged segments on an RFC 6298 timer driven by the injected `TimeProvider`;
- reassembles out-of-order segments within its receive window;
- honours the peer's window, including a zero window with probes;
- gives up with RST after the retry limit ADR-0219 sets.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. A tunnel over UDP loses packets, and a fault can drop them on purpose, so the stand-in must recover. ADR-0219 (BL-2703) sets the limits. BL-2709 built the in-order path.

Oracle: specification: RFC 9293 section 3.8 (retransmission, window management, zero-window probing) and RFC 6298 (RTO computation, backoff, minimum of 1 second). All timing is on the injected clock in tests; never `Thread.Sleep`.

## Acceptance criteria

- [ ] A segment whose ACK never comes is resent after the RTO, then with doubled backoff, and the connection is reset after the retry limit (tests with a manual `TimeProvider`).
- [ ] Out-of-order segments within the window are held and delivered in order once the gap fills (a test).
- [ ] A zero window stops sending and probes on the persist timer, and a window update resumes (a test).
- [ ] The RTO follows RFC 6298's formulas for a sequence of measured round trips (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: 15 retransmissions, TIME-WAIT 2 minutes, no congestion control or SACK; one criterion added.
- 2026-12-11: Backlog -> Doing.
