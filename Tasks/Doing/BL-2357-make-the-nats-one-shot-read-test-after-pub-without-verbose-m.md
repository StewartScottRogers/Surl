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
completed:
---
# BL-2357 — Make the NATS one-shot read test after PUB without verbose mode pass under a loaded test run

## Goal

`ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered` passes on every run of the whole fast suite.

## Context

The test (`Surl.Extended.Protocol.Nats.UnitTests/NatsServerConnectionTests.PublishingConnections.cs`) failed once in a full `dotnet test --filter "TestCategory!=Integration"` run on lane 4 during BL-2330 (2026-12-03) and passed when its project ran alone (258 of 258). BL-2310's Log records the same test failing twice at integration. ADR-0100 decision 3.11 is the rule it pins.

## Acceptance criteria

- [ ] The Notes state the cause of the intermittent failure, found in the test or the server.
- [ ] The test no longer depends on thread scheduling, and passes 50 consecutive runs of its project.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
