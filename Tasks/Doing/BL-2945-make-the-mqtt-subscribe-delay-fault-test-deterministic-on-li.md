---
id: BL-2945
title: Make the MQTT SUBSCRIBE delay fault test deterministic on Linux
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Protocol.Mqtt.UnitTests/MqttFaultTests.cs]
requirement: none
created: 2026-12-17
completed:
---
# BL-2945 — Make the MQTT SUBSCRIBE delay fault test deterministic on Linux

## Goal

`MqttFaultTests.ServeAsync_SubscribeDelayRule_HoldsTheSubAckUntilTheClockAdvances500Ms_WithTheIdleClockPaused` passes every run on Windows, Linux and macOS, by waiting on a signal instead of racing the serving task.

## Context

CI run 50223975250 (commit fe21af2df) failed on ubuntu-latest only. The failure was `CollectionAssert.AreEqual failed. Different number of elements.` in `Surl.Protocol.Mqtt.UnitTests` (1 failed, 319 passed), and Windows and macOS passed. A red Linux job blocks the merge to master. Test at `Protocols/Messaging/Surl.Protocol.Mqtt.UnitTests/MqttFaultTests.cs` line ~199 (ADR-0141). It waits for `idleClock.FirstPause`, then reads `connection.WrittenBytes` and advances the `ManualTimeProvider`. Likely races: the idle-clock pause comes before the delay timer is registered with the clock, so `Advance` fires before the timer exists; or the CONNACK write and the pause are not ordered as the test assumes. Find which assertion fails, for example by repeating the test many times in a loop (`dotnet test --filter` in a loop) or by reasoning from the code. Fix the test to wait for the real precondition. If the server orders things wrongly, fix the server and say so. Look for the same pattern in sibling fault tests (MQTT, and other servers using `RecordingIdleClock` and `FirstPause`), and fix any with the same race.

## Acceptance criteria

- [ ] The Log names the race (which assertion failed and why) with evidence.
- [ ] The test waits on a deterministic signal, not on timing; running it 200 times in a row passes (count in the Log).
- [ ] Any sibling test with the same pattern is fixed or named in the Log as not affected.
- [ ] Fast tests green; the next CI run's Linux Build and test job passes.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
