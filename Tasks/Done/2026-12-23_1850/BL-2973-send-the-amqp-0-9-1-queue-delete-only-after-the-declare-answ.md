---
id: BL-2973
title: Send the AMQP 0-9-1 queue delete only after the declare answer in the bus files test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2973 — Send the AMQP 0-9-1 queue delete only after the declare answer in the bus files test

## Goal

`QueueDeclareAndDelete_OfADurableQueue_AreInTheBusFilesAsEachAnswerIsWritten` passes however slowly the declare's answer is written.

## Context

The coordinator's whole fast suite on 1e2ab908b failed on this test alone (BL-2964's): expected Succeeded, got UnknownQueue. Its
client sent queue.declare and queue.delete together, so on a busy machine the delete could rightly be saved before the declare's
answer was written and looked at. The server was right: each answer still followed its own save.

## Acceptance criteria

- [x] The test sends queue.delete only once the declare's answer has been looked at.
- [x] With a 300 ms pause before that look the old test fails with the same error and the new one passes.
- [x] The test still fails when the server does not hold its answer for the save.

## Notes

- 2026-12-22: The test project passed 20 runs in a row, 475 tests each, four at a time. No other test has the pattern.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. The race was in the test; the server was right
