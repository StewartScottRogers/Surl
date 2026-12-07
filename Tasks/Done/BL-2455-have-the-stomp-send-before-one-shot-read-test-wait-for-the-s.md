---
id: BL-2455
title: Have the STOMP SEND-before-one-shot-read test wait for the server to consume the SEND bytes, not for the bus to retain them
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: none
created: 2026-12-07
completed: 2026-12-07
---
# BL-2455 — Have the STOMP SEND-before-one-shot-read test wait for the server to consume the SEND bytes, not for the bus to retain them

## Goal

`Send_WithoutReceipt_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered` again proves that a later connection's `WaitForEarlierConnectionsAsync` waits for the STOMP connection's `SEND`, and stays deterministic.

## Context

BL-2454 (2026-12-07) replaced the test's 100 ms delay with `WaitUntilRetainedAsync`, which polls until the `news` message is retained before the later connection joins `PublishingConnections`. That removed the flake, but it also means the wait is satisfied before the join: the test no longer shows that the join waits for the publisher (ADR-0100 decision 3.11; BL-2307).

What the guarantee covers is bytes the server has already read from the client. So the deterministic point to join is "the server has consumed the `SEND` frame's bytes from the fake connection", not "the message is on the bus". Give `StompTestSession` (in `Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests/StompTestSession.cs`) a way to await that its input has been fully read, then join, then call `WaitForEarlierConnectionsAsync`, then assert on the retained message. File: `StompServerConnectionTests.PublishingConnections.cs`.

## Acceptance criteria

- [x] The test joins `PublishingConnections` after the server has read the `SEND` bytes and before it asserts the message is retained; it has no fixed wall-clock delay and no poll on the retained message before the join.
- [x] The test fails if `StompServerConnection` stops joining `PublishingConnections` (check by commenting the join out locally).
- [x] `dotnet test` of the project passes 20 times in a row.

## Notes

## Log

- 2026-12-07: Created.
- 2026-12-07: Backlog -> Doing.
- 2026-12-07: Doing -> Done. STOMP SEND test now holds the publish open, joins after the server has read the SEND bytes, and fails if the join is removed; 20/20 passes.
