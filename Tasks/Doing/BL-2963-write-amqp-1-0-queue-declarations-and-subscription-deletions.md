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
completed:
---
# BL-2963 — Write AMQP 1.0 queue declarations and subscription deletions to the data directory

## Goal

A durable queue an AMQP 1.0 attach declares, and a kept subscription a closed detach or a replacement deletes, are as the client left them after a restart.

## Context

Found by reading while doing BL-2961. Only `SaveBusAsync` in `Amqp1ContainerConnection` writes the bus, after a stored transfer, a commit and a settlement. The queue declare of an attach (`Amqp1BusNodeDirectory`), the declare and bind of a subscription queue and `DeleteQueueIfDescribed` (closed detach, replaced subscription, in `Amqp1ContainerConnection.Subscriptions.cs`) save nothing, so a deleted subscription comes back, and a new one is lost, unless something else saves. No test shows it yet. Save without cancellation, noting a failed write.

## Acceptance criteria

- [ ] Unit tests with no network attach a durable subscription, restart over the bus files and find its queue; then close-detach it, restart and find none.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
