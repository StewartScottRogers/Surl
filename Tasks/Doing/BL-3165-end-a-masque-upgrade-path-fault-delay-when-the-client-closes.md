---
id: BL-3165
title: End a MASQUE Upgrade-path fault delay when the client closes the connection
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3165 — End a MASQUE Upgrade-path fault delay when the client closes the connection

## Goal

A fault rule's delay on an upgraded (HTTP/1.1) MASQUE connection ends when the client closes or resets the connection.

## Context

BL-3134 and BL-3140 end such delays on HTTP/3. On the Upgrade path `MasqueConnectFaults.FindAsync` holds the CONNECT delay with the `CommandStageFaults.FindAndApplyAsync` overload that watches no connection, and `MasqueFaultingTunnelStream` holds a `receive` delay of a `DATAGRAM` capsule inside the capsule read, so a client that leaves is not noticed until the delay elapses.

## Acceptance criteria

- [ ] A test closes an upgraded connection whose CONNECT is delayed and sees the server end, with a test-side timeout.
- [ ] A test closes an upgraded connection whose datagram is delayed and sees the server end, with a test-side timeout.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
