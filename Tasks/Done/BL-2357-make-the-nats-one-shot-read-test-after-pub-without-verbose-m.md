---
id: BL-2357
title: Make the NATS one-shot read test after PUB without verbose mode pass under a loaded test run
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2357 — Make the NATS one-shot read test after PUB without verbose mode pass under a loaded test run

## Goal

`ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered` passes on every run of the whole fast suite.

## Context

The test (`Surl.Extended.Protocol.Nats.UnitTests/NatsServerConnectionTests.PublishingConnections.cs`) failed once in a full `dotnet test --filter "TestCategory!=Integration"` run on lane 4 during BL-2330 (2026-12-03) and passed when its project ran alone (258 of 258). BL-2310's Log records the same test failing twice at integration. ADR-0100 decision 3.11 is the rule it pins.

## Acceptance criteria

- [x] The Notes state the cause of the intermittent failure, found in the test or the server.
- [x] The test no longer depends on thread scheduling, and passes 50 consecutive runs of its project.

## Notes

Cause: the test sent PUB and then slept 100 ms (a real delay) before a second connection joined the bus's publishing connections. Nothing orders a client's bytes against a later connection (ADR-0100 decision 3.11), so under a loaded run the publisher's handling had not begun when the reader joined, and the one-shot read did not wait for it: pure thread-scheduling dependence in the test, the server is right. Fix: the policy double holds the login on a gate and signals when the server asks for it, so the test joins the reader while the publisher is provably mid-handling, asserts the wait is pending, then releases the gate and awaits the real completion. No sleep. Passed 50 consecutive single-test runs and the project's 258 of 258.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. NATS one-shot read test no longer depends on thread scheduling
