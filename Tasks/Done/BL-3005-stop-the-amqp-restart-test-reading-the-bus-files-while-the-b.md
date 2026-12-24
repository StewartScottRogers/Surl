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
completed: 2026-12-24
---
# BL-3005 — Stop the AMQP restart test reading the bus files while the broker writes them

## Goal

`Amqp0BrokerConnectionTests.Consume_NoAckDeliveryOfWhatAnotherConnectionGaveBack_IsNotInTheQueueAfterARestart` passes every time, and still proves that the delivered message is gone after a restart.

## Context

It failed once in a whole fast suite run on 2026-12-24 (BL-3004) with `MessageBusLoadException: missing, though the queue index names it`, then passed in six reruns of its project and in the next whole run. Likely cause, not proved: the test (`Amqp0BrokerConnectionTests.BusFiles.cs`, line 67) loads a second bus from the same in-memory files in a loop while the broker is still removing the message, so a load can read the queue index just before the message file goes. If the cause is instead that a real restart can meet that state, it is a fault in `Surl.MessageBus`: say so and fix it there.

## Acceptance criteria

- [x] The cause is shown by making the failure happen on purpose, and is written in the Notes.
- [x] The test waits for the broker's write to finish instead of loading files that are still changing, or the production fault is fixed with a test that failed first.
- [x] No other test in the project loads bus files while a broker may be writing them, or each that did is fixed.

## Notes

- Cause, reproduced on purpose with a throwaway test (not committed): a file system wrapper let the broker save after the
  second bus had read the queue index and before it read the message file. The load threw the same
  `MessageBusLoadException: missing, though the queue index names it`, every time.
- Not a fault a restart can meet, by reading `MessageBus.SaveQueuesAsync`: a save writes new message files, then renames
  the new index over the old one, then deletes the files the new index does not name, and saves run one at a time. A
  process that stops at any point leaves an index whose files all exist (at worst an orphan file beside it). Only a load
  running while another bus is saving sees the gap, and a restart loads once the old process has stopped. Power loss
  reordering unflushed writes was not examined. `Surl.MessageBus` is unchanged.
- Fix: the test waits for the file system to report the message file deleted (the save's last step), then loads once.
- The project's other loads of bus files run after `ServeAsync` has ended, or inside the write of an answer while the
  only connection is waiting on that write (`QueueDeclareAndDelete_...`, BL-2973). None needed changing.
- The project passed 479 tests in each of 10 runs after the fix.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. The no-ack restart test waits for the bus's save before loading its files
