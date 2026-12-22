---
id: BL-2706
title: Answer WireGuard handshake initiations in Surl.Extended.Protocol.WireGuard
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2705, BL-2789]
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests, Surl.slnx]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2706 — Answer WireGuard handshake initiations in Surl.Extended.Protocol.WireGuard

## Goal

`Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitLibrary` is an `IDatagramProtocolServer`. It reads a type 1 handshake initiation from an allowed peer, checks `mac1` (and `mac2` when under load), answers a type 2 handshake response, and keeps the session's keys and indexes.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. BL-2705 built the Noise responder.

The server receives its datagrams through the listener seam (`IDatagramFlow`) and constructs no socket. Allowed peers and keys arrive as constructor data; BL-2712 adds the options. A handshake judged is published as the login event ADR-0219 names.

Oracle: specification (ADR-0210): the whitepaper section 5.4.2 (initiation layout: type, reserved, sender index, ephemeral, encrypted static, encrypted timestamp, `mac1`, `mac2`), 5.4.3 (response), 5.4.4 (`mac1` and `mac2`), and the replay rule for timestamps (a timestamp not newer than the last one is refused). Test messages are built with BL-2705's initiator.

## Acceptance criteria

- [x] The project and its `.UnitTests` twin exist in `Protocols/Proxy/`, are listed in `Surl.slnx` in ordinal order, and have a `CLAUDE.md`.
- [x] A valid initiation from an allowed peer is answered with a 92-byte type 2 response whose `mac1` is valid, and the session's receiver index is recorded (tests).
- [x] An initiation from an unknown static key, one with a bad `mac1`, and one replaying an older timestamp get no answer, and each publishes the refusal event ADR-0219 names (tests).
- [x] Messages of the wrong length or type are dropped without an answer (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library is at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: depends on BL-2789 (the event); adds IWireGuardRandom, the login event and the established event; three criteria added.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Resumed after a coordinator crash; handshake server finished, library measured at 100% line and 100% branch, CA1502 clean.
- 2026-12-11: Doing -> Done. Handshake initiations answered; library at 100% line and branch
