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
completed: 2026-12-17
---
# BL-2945 — Make the MQTT SUBSCRIBE delay fault test deterministic on Linux

## Goal

`MqttFaultTests.ServeAsync_SubscribeDelayRule_HoldsTheSubAckUntilTheClockAdvances500Ms_WithTheIdleClockPaused` passes every run on Windows, Linux and macOS, by waiting on a signal instead of racing the serving task.

## Context

CI run 50223975250 (commit fe21af2df) failed on ubuntu-latest only. The failure was `CollectionAssert.AreEqual failed. Different number of elements.` in `Surl.Protocol.Mqtt.UnitTests` (1 failed, 319 passed), and Windows and macOS passed. A red Linux job blocks the merge to master. Test at `Protocols/Messaging/Surl.Protocol.Mqtt.UnitTests/MqttFaultTests.cs` line ~199 (ADR-0141). It waits for `idleClock.FirstPause`, then reads `connection.WrittenBytes` and advances the `ManualTimeProvider`. Likely races: the idle-clock pause comes before the delay timer is registered with the clock, so `Advance` fires before the timer exists; or the CONNACK write and the pause are not ordered as the test assumes. Find which assertion fails, for example by repeating the test many times in a loop (`dotnet test --filter` in a loop) or by reasoning from the code. Fix the test to wait for the real precondition. If the server orders things wrongly, fix the server and say so. Look for the same pattern in sibling fault tests (MQTT, and other servers using `RecordingIdleClock` and `FirstPause`), and fix any with the same race.

## Acceptance criteria

- [x] The Log names the race (which assertion failed and why) with evidence.
- [x] The test waits on a deterministic signal, not on timing; running it 200 times in a row passes (count in the Log).
- [x] Any sibling test with the same pattern is fixed or named in the Log as not affected.
- [x] Fast tests green; the next CI run's Linux Build and test job passes.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Race found. On Windows under CPU stress (one busy job per core) the test failed 9 runs in 15, at `Assert.IsTrue(pausedAfter499Ms)` (line 216), not at the CI run's "Different number of elements" (that is the later `CollectionAssert` on the same hold, a Linux timing of the same cause). Cause: the test's `InMemoryConnection` half-closes when its script is exhausted, and `CommandStageFaults.HoldAsync` races the delay against `WatchForPeerCloseAsync`. When the server had read ahead to the end of the one-chunk script, the watch answered `PeerClosed` at once, the hold ended without the clock advancing, the idle clock restarted, and SUBACK was written early. `FirstPause` is signalled correctly after the delay timer exists; the server's ordering is right. Fix (test only): `StartServing` and the `ServeAsync` helper in `MqttFaultTests.cs` pass `peerHalfClosesWhenExhausted: false`, so the client stays connected through the hold, as `InMemoryConnection`'s own doc says a full-length hold test must.
- 2026-12-17: Evidence after the fix: 39 separate `dotnet test` runs under CPU stress, 0 failures (before: 9 of 15); one test process looping the test body 200 times under CPU stress, passed (temporary loop method, not committed). Mqtt tests 320 passed.
- 2026-12-17: Siblings: every `FirstPause` user was checked. Ws, Ldap, Ftp, Smb, Rtsp, Http, Dict, Gopher, Imap, Pop3, Smtp, Amqp1, Nats, Telnet and Mqtt use `peerHalfClosesWhenExhausted: false`, a reset script or an unwatched wrapper, or have no `InMemoryConnection`. `Amqp0BrokerConnectionTests.Faults.cs` `Publish_UnderADelayRule_...` had the same latent race and now passes `peerHalfClosesWhenExhausted: false` too (460 pass). Kafka's harness hands the broker a transport that does not watch, so not affected. The extended HTTP-style servers and others with no `InMemoryConnection` use other transports, not affected.
- 2026-12-17: The last box (the next CI run's Linux Build and test job passes) is left unticked on purpose: the coordinator ticks it after the next CI run.
- 2026-12-17: Doing -> Blocked. Waiting for the next CI run on factory/phase-1
- 2026-12-17: Coordinator: CI run 50235960024 on 0fb76cd17 (the fix): Build and test (ubuntu-latest) success, and Windows success too. The Linux box is ticked.
- 2026-12-17: Blocked -> Doing. CI run 50235960024 Linux job passed
- 2026-12-17: Doing -> Done. Race fixed; Linux CI green on run 50235960024
