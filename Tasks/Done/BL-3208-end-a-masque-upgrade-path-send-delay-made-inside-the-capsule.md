---
id: BL-3208
title: End a MASQUE Upgrade-path send delay made inside the capsule read when the client closes the connection
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitLibrary, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3208 — End a MASQUE Upgrade-path send delay made inside the capsule read when the client closes the connection

## Goal

A `send` fault delay on an upgraded (HTTP/1.1) MASQUE connection that is held inside the capsule read ends when the client closes or resets the connection.

## Context

BL-3165 watches the connection only for a `receive` hold, because `MasqueFaultingTunnelStream` cannot know whether the capsule reader is reading during a `send`. `MasqueIpTunnel` sends echo replies, ICMP errors and capsules answers from inside its capsule read loop, so a `send` delay there leaves a departed client unnoticed until the delay elapses.

## Acceptance criteria

- [x] A test closes an upgraded `connect-ip` connection whose ICMP echo reply is delayed and sees the server end, with a test-side timeout.

## Notes

- `MasqueClientDepartureWatch` watches the upgraded connection during any datagram hold (`receive` or `send`) while no capsule read is waiting on it; a read ends the watch first, and it starts again when the read returns with a hold still in place.
- Coverage: 100% line and branch, 0 failing members in Surl.Extended.Protocol.Masque.UnitLibrary.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. A send or receive fault delay on an upgraded MASQUE connection ends when the client closes or resets it
