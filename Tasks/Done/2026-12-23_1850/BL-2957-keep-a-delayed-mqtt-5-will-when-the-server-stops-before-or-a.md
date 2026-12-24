---
id: BL-2957
title: Keep a delayed MQTT 5 Will when the server stops before or as its delay runs out
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests, Application/Surl.Api.UnitTests, Documentation/Conformance/Extended/Mqtt5.md, Documentation/Planning/Decisions/ADR-0093-how-the-mqtt-5-broker-answers-mqtt5-mqtt5s-and-mqtt5-ws.md, Documentation/Planning/Decisions/ADR-0200-the-shared-stores-are-an-open-extension-point-keyed-by-store-name.md]
requirement: none
created: 2026-12-22
completed: 2026-12-22
---
# BL-2957 — Keep a delayed MQTT 5 Will when the server stops before or as its delay runs out

## Goal

A retained Will whose delay has not run out when the server stops, or runs out as it stops, is not lost.

## Context

Found while doing BL-2954. `Mqtt5BrokerState` holds pending Wills only in memory, so one still waiting out its Will Delay Interval at shutdown is never published. The timer in `ScheduleWill` starts `PublishWhenDueAsync` and nothing waits for it, so a process exiting at that moment can cut the save off. Found by reading; no test shows it yet. Decide from the MQTT 5 specification (section 3.1.2.5) what a stopping broker does with a pending Will.

## Acceptance criteria

- [x] Unit tests with no network and a manual clock stop the server before the delay runs out and while the save of a due Will is under way, and read the outcome decided in Context back from the bus files.

## Notes

- Decided (ADR-0093 Amendment 2026-12-22): a stopping server publishes every pending Will and waits for the write of a due one (MQTT 5.0 3.1.2.5, [MQTT-3.1.2-8]: the Session ends at the stop). Run by the sessions store's save, so only with `--directory`.
- Both faults were shown first by `Mqtt5WillAtStopTests` against a do-nothing stop method, and the wiring by `SurlServerTests.StopAsync_WithADelayedRetainedMqtt5WillPending_TheNextStartHoldsIt`.
- `touches` widened: the stop hook is `ISurlStore.SaveAsync`, in Surl.Composition.Stores.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Done. A stopping server publishes every pending MQTT 5 Will and waits for the write of a due one (ADR-0093 Amendment 2026-12-22).
