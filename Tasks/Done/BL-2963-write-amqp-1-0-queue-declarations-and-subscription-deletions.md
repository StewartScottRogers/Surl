---
id: BL-2963
title: Write AMQP 1.0 queue declarations and subscription deletions to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2963 — Write AMQP 1.0 queue declarations and subscription deletions to the data directory

## Goal

A durable queue an AMQP 1.0 attach declares, and a kept subscription a closed detach or a replacement deletes, are as the client left them after a restart.

## Context

Found by reading while doing BL-2961. Only `SaveBusAsync` in `Amqp1ContainerConnection` writes the bus, after a stored transfer, a commit and a settlement. The queue declare of an attach (`Amqp1BusNodeDirectory`), the declare and bind of a subscription queue and `DeleteQueueIfDescribed` (closed detach, replaced subscription, in `Amqp1ContainerConnection.Subscriptions.cs`) save nothing, so a deleted subscription comes back, and a new one is lost, unless something else saves. No test shows it yet. Save without cancellation, noting a failed write.

## Acceptance criteria

- [x] Unit tests with no network attach a durable subscription, restart over the bus files and find its queue; then close-detach it, restart and find none.

## Notes

Fix: `SaveBusAsync` (never cancelled, a failed write noted) now runs before the answering `attach`, before a `detach`, `end` or `close` is answered or written by the container, and once more when the connection ends. That last one and the ones at link endings also store the redelivered mark of what was taken and not settled. Tests: `Amqp1ContainerConnectionTests.DeclarationPersisted.cs`; 11 of the 12 new cases failed before the fix (the replacement case passed only because nothing was stored at all). Library coverage 100% line and branch.

Audit (read-only) of every caller of a `Surl.MessageBus` member that changes persisted state (retained messages, durable queues with their messages, bindings and redelivered marks, topic logs, committed offsets):

| Bus members | Caller | Saved, uncancelled, before the answer? |
| --- | --- | --- |
| `Publish` | `Surl.Protocol.Mqtt` PUBLISH | Yes |
| `BusConnection.Publish` (PUBLISH, Will) | `Surl.Extended.Protocol.Mqtt5` | Yes |
| `DeclareQueue` (+ excluded publisher), `BindSubscriptionQueue`, `DeleteQueue`, `DeleteQueueIfDescribed` | `Amqp1` attach and detach | Yes, since this task |
| `PublishToQueue`, `Publish`, `PublishBatch`, `Acknowledge`, `Reject` | `Amqp1` transfer, discharge, disposition | Yes (BL-2951, BL-2961); a rollback's return to the queue is written at the next link, session or connection end |
| consumer and connection end (requeue) | `Amqp1` | Yes, since this task |
| `DeclareQueue`, `BindQueue`, `UnbindQueue`, `PurgeQueue`, `DeleteQueue`, `Publish`, `PublishToConsumedQueues`, `PublishToQueue`, `GetFromQueue`, `AcknowledgeGet`, `RejectGet`, `Acknowledge`, `Reject` | `Amqp0` channel frames | Gap: saved after the answer is queued, and not at all on a connection exception (BL-2964) |
| consumer and connection end | `Amqp0` | Gap (BL-2964) |
| `Publish`, `DeclareQueue`, `PublishToQueue`, `Acknowledge`, `Reject` | `stomp://` frames and violations | Yes |
| consumer and connection end | `stomp://` | Gap (BL-2965) |
| `Publish`, `DeclareQueue`, `PublishToQueue`, `Acknowledge`, `Reject` | STOMP WebSocket frames, violations, auto delivery | Yes |
| consumer and connection end | STOMP WebSocket | Gap (BL-2966) |
| `Publish` | NATS PUB, WAMP PUBLISH, Redis PUBLISH | Yes |
| `CreateLog`, `PublishBatch`, `CommitOffset` | Kafka Metadata, CreateTopics, Produce, OffsetCommit | Yes |
| `SeedPublish`, `SeedEnqueue` | `Surl.Composition.Stores` (control endpoint, `Surl.Api`, `Surl.Mcp`) | Gap: saved under the caller's token (BL-2967) |
| `Reset`, `Restore` | `Surl.Composition.Stores` | Not needed: refused for a bus with files |
| `Subscribe` only | GraphQL WebSocket | Nothing persisted |
| `Publish` | `MqttUpstreamTestCaseServer` (test harness) | Not needed: its bus has no files |

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. AMQP 1.0 queue declarations, subscription deletions and redelivered marks are in the data directory before the client is told; audit filed BL-2964 to BL-2967
