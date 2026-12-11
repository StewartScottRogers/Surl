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
completed: 2026-12-11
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

- [x] A segment whose ACK never comes is resent after the RTO, then with doubled backoff, and the connection is reset after the retry limit (tests with a manual `TimeProvider`).
- [x] Out-of-order segments within the window are held and delivered in order once the gap fills (a test).
- [x] A zero window stops sending and probes on the persist timer, and a window update resumes (a test).
- [x] The RTO follows RFC 6298's formulas for a sequence of measured round trips (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- FIN-WAIT-2 gap from BL-2709: neither ADR-0219 nor RFC 9293 names a timeout, so `TcpLimits.FinWait2Timeout` defaults to 60 seconds (Linux's `tcp_fin_timeout`), after which the connection is reset. A configurable limit, tested with the manual clock.
- Design: one `ITimer` per connection from the injected `TimeProvider`, re-armed for the next deadline (retransmit, persist or FIN-WAIT-2). `RetransmissionTimeout` holds RFC 6298's formulas (G = 1 ms; 3 s after a retransmitted SYN-ACK, section 5.7).
- Zero window: the persist probe is one byte of queued data sent on the RTO; the retransmission timer then repeats it, and an expiry that follows an answer from a peer still advertising a zero window is not counted against the retry limit, so a live peer is probed indefinitely while a silent one is reset after 15.
- On expiry everything unacknowledged is resent from the oldest byte (no SACK, so there is no way to tell which segment was lost).
- `TunnelReceiveOutcome.TcpOutOfOrderDropped` became `TcpOutOfOrderQueued` (the segment is now held); `TcpLimits` gained `MaxRetransmissions` and `FinWait2Timeout` at the end of its parameters.
- The test project's `ManualTimeProvider` now implements `CreateTimer`, firing timers in due order as `Advance` passes them.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: 15 retransmissions, TIME-WAIT 2 minutes, no congestion control or SACK; one criterion added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Retransmission on RFC 6298's timer, out-of-order reassembly, peer window with zero-window probes, RST after 15 retransmissions, FIN-WAIT-2 timeout of 60 s; library at 100% line and branch coverage
