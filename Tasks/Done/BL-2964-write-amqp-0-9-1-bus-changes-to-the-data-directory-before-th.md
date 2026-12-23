---
id: BL-2964
title: Write AMQP 0-9-1 bus changes to the data directory before the client is answered and when a connection ends
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2964 — Write AMQP 0-9-1 bus changes to the data directory before the client is answered and when a connection ends

## Goal

What a client changes over `amqp://` in a durable queue or an exchange is in the data directory before the client is told, and a connection that ends leaves what it took and did not settle marked redelivered there.

## Context

Found by reading in BL-2963's audit of the message bus's callers; prove each with a failing test first, as `Amqp1ContainerConnectionTests.DeclarationPersisted.cs` does.

- `Amqp0BrokerConnection.Channels.cs` `AnswerChannelFrameAsync` saves after `AnswerOnChannel`, which has already queued the answer (`declare-ok`, `bind-ok`, `unbind-ok`, `purge-ok`, `delete-ok`, `get-ok`, `basic.return`, the confirm, `commit-ok`) on the outbound channel its writer drains side by side, so the client can be answered before the save.
- An `Amqp0ConnectionException` thrown after a change (a publish that reached some queues before a full one refused a persistent message) closes with no save.
- `ServeAsync` disposes the consumers and the bus connection with no save, so a delivery made by `Consume` (marked handed out, never saved by the delivery) restarts unmarked.

Save without cancellation, noting a failed write.

## Acceptance criteria

- [x] A unit test with no network finds a declared durable queue, and a deleted one gone, in the bus files at the moment `declare-ok` and `delete-ok` are written.
- [x] A unit test restarts over the bus files after a publish that ends the connection with `resource-error` and finds the message the other queue took.
- [x] A unit test takes a durable message without acknowledging it, ends the connection, restarts and finds it redelivered.

## Notes

- Design: a write of no bytes is queued ahead of each channel frame's answer and holds the outbound writer until that frame's save has ended, so the queue's order is unchanged. The connection's end saves once more after the bus connection is disposed. MessageBus already writes no file for a frame that changed nothing.
- The plain `basic.get` and `basic.consume` restart tests passed before the fix (the frame's save already held the hand-out). The end-of-connection fault shows only when a delivery is one nothing else saved; its failing test publishes on the bus itself.
- Coverage of the library: line 100%, branch 100%, 0 failing members.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. AMQP 0-9-1 bus changes are saved before the client is answered and when a connection ends
