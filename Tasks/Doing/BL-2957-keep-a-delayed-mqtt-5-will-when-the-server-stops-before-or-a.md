---
id: BL-2957
title: Keep a delayed MQTT 5 Will when the server stops before or as its delay runs out
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: none
created: 2026-12-22
completed:
---
# BL-2957 — Keep a delayed MQTT 5 Will when the server stops before or as its delay runs out

## Goal

A retained Will whose delay has not run out when the server stops, or runs out as it stops, is not lost.

## Context

Found while doing BL-2954. `Mqtt5BrokerState` holds pending Wills only in memory, so one still waiting out its Will Delay Interval at shutdown is never published. The timer in `ScheduleWill` starts `PublishWhenDueAsync` and nothing waits for it, so a process exiting at that moment can cut the save off. Found by reading; no test shows it yet. Decide from the MQTT 5 specification (section 3.1.2.5) what a stopping broker does with a pending Will.

## Acceptance criteria

- [ ] Unit tests with no network and a manual clock stop the server before the delay runs out and while the save of a due Will is under way, and read the outcome decided in Context back from the bus files.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
