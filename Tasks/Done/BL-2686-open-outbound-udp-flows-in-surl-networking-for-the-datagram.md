---
id: BL-2686
title: Open outbound UDP flows in Surl.Networking for the datagram seam
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2685]
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests, Application/Surl.Composition.UnitLibrary/ComposedProtocolServices.cs, Application/Surl.Composition.UnitLibrary/CLAUDE.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2686 — Open outbound UDP flows in Surl.Networking for the datagram seam

## Goal

`Surl.Networking` implements BL-2685's outbound datagram seam with real UDP sockets, and the composition hands that implementation to protocol servers through `ComposedProtocolServices`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. Only `Surl.Networking` constructs sockets (root `CLAUDE.md`).

The TCP origin connector already in `Surl.Networking` is the model, with its destination checks and limits (ADR-0006). The composition exposes it beside the existing `IOriginConnector`, with one member and one line.

## Acceptance criteria

- [x] The socket implementation sends a datagram to a loopback UDP echo bound by the test and receives the echo (a fast test on loopback, not `Integration`, as the other loopback tests in `Surl.Networking.UnitTests` are).
- [x] A destination the seam refuses, an unresolvable host, and a send after disposal each give the seam's failure type (tests). `SocketUdpOriginConnector` holds the same `AllowedOriginRule` object as the TCP connector and refuses the instance's own bound end points (tests).
- [x] `ComposedProtocolServices` exposes the seam, and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` names it.
- [x] The tests pass on Windows, Linux and macOS, with no platform-only text.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Measured with Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary: 0 failing members (100% line, 100% branch, CA1502 <= 10, CRAP <= 30). The resolve-then-check steps moved into OriginResolution, which the TCP connector uses too.
## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: `SocketUdpOriginConnector` shares the TCP connector's allowed-origin rule and refuses the instance's own end points (decision 4); criterion 2 extended.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. SocketUdpOriginConnector opens real UDP flows over the shared allowed-origin rule; ComposedProtocolServices.UdpOriginConnector exposes it
