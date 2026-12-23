---
id: BL-2961
title: Write the acknowledgement of an AMQP 1.0 queue delivery to the data directory
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2961 — Write the acknowledgement of an AMQP 1.0 queue delivery to the data directory

## Goal

A durable queue message an AMQP 1.0 client has settled, or was sent pre-settled, is not delivered again after a restart.

## Context

Found by reading while doing BL-2958. `Amqp1ContainerConnection` saves the bus only after storing a transfer and after a transaction commit. A pre-settled delivery (`FinishDelivery`), a skipped subscription-queue message (`ClaimQueueMessage`) and a disposition outcome (`SettleSentAsync`), all in `Amqp1ContainerConnection.Deliveries.cs`, settle on the bus and save nothing. No test shows it yet. Save without cancellation, noting a failed write.

## Acceptance criteria

- [x] Unit tests with no network settle a durable queue message by a pre-settled delivery and by an `accepted` disposition, restart over the bus files and find the queue empty.

## Notes

- Saves: after a disposition and after a commit, before any settled disposition the container owes; after the last frame of a pre-settled delivery; after a subscription link skips a message. A rollback saves nothing (it removes no message).
- accepted and rejected remove the message; released, modified and settled-with-no-outcome put it back and the save records it redelivered; modified undeliverable-here keeps it claimed. A transactional outcome is applied and saved at the commit only.
- A pre-settled delivery only partly written when its link, session or connection ends stays in its queue.
- Tests: Amqp1ContainerConnectionTests.SettlementPersisted.cs (12 failed before the change). Library coverage 100% line and branch. Follow-up: BL-2963.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. An AMQP 1.0 client's settled or pre-settled queue delivery is written to the data directory, so a restart does not deliver it again.
