---
id: BL-2709
title: Accept passive TCP connections in Surl.TunnelIp: handshake, in-order data, FIN and RST (RFC 9293)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2708]
touches: [Protocols/Proxy/Surl.TunnelIp.UnitLibrary, Protocols/Proxy/Surl.TunnelIp.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2709 — Accept passive TCP connections in Surl.TunnelIp: handshake, in-order data, FIN and RST (RFC 9293)

## Goal

`Surl.TunnelIp` does the following for listened ports:
- accepts TCP connections (SYN, SYN-ACK, ACK) and exposes each as an `IConnection`;
- delivers in-order segments and acknowledges them;
- closes with FIN in both directions, and answers RST to a SYN for a port nobody listens on.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. BL-2708 built the IP layer.

The `IConnection` shape is `Surl.Protocol.Abstractions`', so a composed server reads a tunnel connection as it reads a TCP one. The initial sequence number comes from the injected random source. Out-of-order segments and retransmission come in BL-2710; here an out-of-order segment is dropped and the last ACK repeated.

Oracle: specification: RFC 9293 sections 3.5 (connection establishment), 3.6 (closing), 3.10 (event processing for LISTEN, SYN-RECEIVED, ESTABLISHED, CLOSE-WAIT, LAST-ACK, FIN-WAIT, TIME-WAIT), and the MSS option. Test segments are written by hand.

## Acceptance criteria

- [x] A SYN to a listened port gets a SYN-ACK with the MSS option, and the final ACK yields an `IConnection` (a test).
- [x] Data segments in order are read from the connection and acknowledged, and bytes written to the connection leave as segments within the peer's window (tests).
- [x] A FIN from the peer ends reading. Closing the connection sends FIN. A SYN to an unlistened port gets RST (tests).
- [x] A segment with a bad checksum or outside the window is dropped (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0219 decided: ISN from IIdentifierRandom (so --random-seed repeats it); MSS from --wireguard-mtu (MTU less 40); limits are in decision 4. Criteria unchanged.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Passive TCP in Surl.TunnelIp: handshake with MSS, in-order data with ACK, FIN both ways, RST; 100% line and branch coverage; 94 fast test projects green
