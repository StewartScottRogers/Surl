---
id: BL-2201
title: Release an AMQP 0-9-1 connection's bus connection when a heartbeat write fails
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2201 — Release an AMQP 0-9-1 connection's bus connection when a heartbeat write fails

## Goal

An AMQP 0-9-1 connection whose heartbeat write throws still releases its consumers and bus connection, so unsettled deliveries go back to their queues.

## Context

Found by the code review of BL-2182 (2026-11-28), by reading the code; nothing was run. In `Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary`, `SendHeartbeatsAsync` (`Amqp0BrokerConnection.Heartbeats.cs`) catches only its own cancellation, and `ServeAsync` (`Amqp0BrokerConnection.cs`) awaits `heartbeatsRunning` directly. An `IOException` from a heartbeat write therefore leaves `ServeAsync` there: `consumers.RemoveOwnedBy`, the bus connection's disposal, `FinishWritingAsync` and the disposal of the cancellation sources are all skipped. Start with a failing test; if it passes on unchanged code, close with no production change and say so in Notes. Stand-in: a test that drops a consuming client sees its unacknowledged message ready again.

## Acceptance criteria

- [ ] A test with a connection whose heartbeat write throws `IOException`, after a delivery the client never acknowledged, shows the message ready in its queue again once `ServeAsync` has ended.
- [ ] The same test shows the `IOException` still escapes `ServeAsync`.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
