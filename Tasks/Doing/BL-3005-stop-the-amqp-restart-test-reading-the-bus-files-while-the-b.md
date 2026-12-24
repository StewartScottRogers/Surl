---
id: BL-3005
title: Stop the AMQP restart test reading the bus files while the broker writes them
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3005 — Stop the AMQP restart test reading the bus files while the broker writes them

## Goal

`Amqp0BrokerConnectionTests.Consume_NoAckDeliveryOfWhatAnotherConnectionGaveBack_IsNotInTheQueueAfterARestart` passes every time, and still proves that the delivered message is gone after a restart.

## Context

It failed once in a whole fast suite run on 2026-12-24 (BL-3004) with `MessageBusLoadException: missing, though the queue index names it`, then passed in six reruns of its project and in the next whole run. Likely cause, not proved: the test (`Amqp0BrokerConnectionTests.BusFiles.cs`, line 67) loads a second bus from the same in-memory files in a loop while the broker is still removing the message, so a load can read the queue index just before the message file goes. If the cause is instead that a real restart can meet that state, it is a fault in `Surl.MessageBus`: say so and fix it there.

## Acceptance criteria

- [ ] The cause is shown by making the failure happen on purpose, and is written in the Notes.
- [ ] The test waits for the broker's write to finish instead of loading files that are still changing, or the production fault is fixed with a test that failed first.
- [ ] No other test in the project loads bus files while a broker may be writing them, or each that did is fixed.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
