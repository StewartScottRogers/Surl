---
id: BL-2454
title: Make the STOMP SEND-before-one-shot-read test wait for the SEND to reach the bus instead of a 100 ms delay
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2454 — Make the STOMP SEND-before-one-shot-read test wait for the SEND to reach the bus instead of a 100 ms delay

## Goal

`StompServerConnectionTests.Send_WithoutReceipt_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered` passes on every run, however loaded the machine.

## Context

On 2026-12-07 the test failed once during a coverage run under load (BL-2451's lane) and passed on the reruns. It is in `Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests/StompServerConnectionTests.PublishingConnections.cs`. After `publisher.Send(...)` it waits a fixed 100 ms (`SettleAsync`, wall clock) for the publisher's connection to read the frame before a later connection joins `PublishingConnections`. The comment there says nothing orders a client's bytes against a later connection (ADR-0100 decision 3.11), so on a loaded machine 100 ms can be too short and the retained message is not yet on the bus.

Replace the fixed delay with a wait on an observable condition: for example, subscribe to the bus (or its event stream) before sending and wait, with a generous timeout, until the `news` message has been published; or poll the retained messages until present. Keep what the test proves: a `SEND` without `receipt` that has reached the server is seen by a later connection's one-shot read. Check `StompServerConnectionTests` for other uses of `SettleAsync` that race the same way and fix them alike.

## Acceptance criteria

- [x] No test in `Surl.Extended.Protocol.Stomp.UnitTests` waits a fixed wall-clock delay to let a frame reach the bus; each waits for the condition itself, with a timeout.
- [x] The test still fails if the server stopped putting a receipt-less `SEND` on the bus.
- [x] `dotnet test` of the project passes 20 times in a row (for example in a loop) with no failure.

## Notes

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. STOMP SEND-before-one-shot-read test waits for the retained message on the bus, not a 100 ms delay; 20 runs green
