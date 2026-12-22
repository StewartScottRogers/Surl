---
id: BL-2842
title: Send the WireGuard passive keepalive 10 seconds after data with nothing to send
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2711]
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2842 — Send the WireGuard passive keepalive 10 seconds after data with nothing to send

## Goal

The WireGuard peer sends a keepalive (an empty transport data message) when 10 seconds (`KEEPALIVE_TIMEOUT`, whitepaper section 6.5) have passed on the injected clock since it received data from a client and it has sent nothing back.

## Context

Left over from BL-2707 and BL-2711. The tunnel's TCP stack acknowledges data at once, so a keepalive matters only after data the stack does not answer (a UDP datagram, an ICMP error, a segment dropped as out of window). Sessions already carry the last-received and last-sent times needed; the timer comes from the `TimeProvider` of the session's exchange (`WireGuardReplyPath.Context`), never `Thread.Sleep`. Start in `WireGuardProtocolServer.ReceiveTransportAsync` and `SendPacketAsync` (`Surl.Extended.Protocol.WireGuard.UnitLibrary`).

## Acceptance criteria

- [x] After a data message from a client and 10 s on a manual clock with nothing sent, the peer sends one empty transport data message on the session's flow (a test).
- [x] A packet sent within the 10 s, or a keepalive received and not data, schedules none (tests).
- [x] The timer ends with the session and with `EndSessions` (a test); no timer leaks past the tunnel's disposal.
- [x] The library stays at 100% line and branch coverage, and `dotnet build -warnaserror` is clean.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Passive keepalive sent 10 s after data with nothing sent (whitepaper 6.5); 100% line/branch measured
