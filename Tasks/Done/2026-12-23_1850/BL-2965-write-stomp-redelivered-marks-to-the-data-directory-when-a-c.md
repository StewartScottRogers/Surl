---
id: BL-2965
title: Write stomp:// redelivered marks to the data directory when a connection ends
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2965 — Write stomp:// redelivered marks to the data directory when a connection ends

## Goal

A `stomp://` client that goes without acknowledging a queue message leaves it marked redelivered in the data directory.

## Context

Found by reading in BL-2963's audit. `StompServerConnection.StopAsync` (`EndSession` and `OnBus.Dispose`) puts unacknowledged queue messages back and saves nothing. The delivery itself marks them handed out without a save, so a restart holds them unmarked. Save once after the bus connection ends, without cancellation, noting a failed write (`SaveBusAsync` in `StompServerConnection.Routing.cs`).

## Acceptance criteria

- [x] A unit test with no network subscribes in `client` ack mode to a queue holding a durable message, ends the connection without ACK, restarts over the bus files and finds the message redelivered.

## Notes

StopAsync saves the bus after OnBus.Dispose, uncancelled. UNSUBSCRIBE was already saved by AnswerAsync (test added). Coverage of Surl.Extended.Protocol.Stomp.UnitLibrary measured at 100% line and branch.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. stomp:// saves the bus when a connection ends, so redelivered marks survive a restart
