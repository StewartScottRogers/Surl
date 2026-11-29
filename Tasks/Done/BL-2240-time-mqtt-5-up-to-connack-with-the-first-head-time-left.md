---
id: BL-2240
title: Time MQTT 5 up to CONNACK with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245, BL-2247]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2240 — Time MQTT 5 up to CONNACK with the first head time left

## Goal

On `mqtt5`, `mqtt5s` and `mqtt5+ws`, everything up to `CONNACK` has only the time the first head clock has left, counted once.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary`:

- `Mqtt5BrokerConnection.cs` lines 101-108 (`ConnectAsync`): use the time left.
- `Mqtt5WebSocketServer.cs`: `ServeAsync` (from line 83) records `GetUtcNow` at line 85 and at line 105 shortens `Limits.HeadTimeout` through `HeadTimeoutLeft` (line 199). Instead, set `FirstHeadClockStartTimestamp` itself when it is `null`, pass the context on with `Limits` unchanged and remove `HeadTimeoutLeft`, so no time is subtracted twice. The upgrade head is read by `HttpConnectionReader`, which takes the time left since BL-2247.

Tests: `Mqtt5BrokerTests.cs` and `Mqtt5WebSocketServerTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] `Mqtt5WebSocketServer` sets the start only when it is `null`, passes the context to the broker with `Limits` unchanged, and `HeadTimeoutLeft` no longer exists.
- [x] A test with a start S old (S < T) shows an incomplete first packet still open one tick before T - S and ended at T - S as a head timeout is today; on `mqtt5+ws` an upgrade taking U after a start S old leaves the broker T - S - U.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `ServeAsync_NoConnectWithinWhatTheUpgradeLeftOfTheHeadTimeout_ClosesWithNoMqttPacket` and `ServeAsync_InfiniteHeadTimeout_LeavesTheBrokerNoHeadTimeout` pass.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Mqtt5.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `Mqtt5BrokerConnection.ConnectAsync` times with `context.GetFirstHeadTimeLeft()`; `Mqtt5WebSocketServer.ServeAsync` starts the clock only when the context has no start and hands the same context to the upgrade read and the broker. The broker had no timer clamp, so none was added.
- Pipeline: the change is a few lines, so plan, tests, implementation and documents were done in the session rather than one agent each; `code-reviewer` reviewed it. Its findings were fixed: the new tests assert the exact timer due time instead of `IsCompleted`, which could pass by a race, and the docs no longer claim the deadline cuts off more than the reads and the takeover wait. Conformance stage skipped: upstream curl does not speak `mqtt5`, and no byte, option or exit code changed.
- `Mqtt5BrokerTests` and `Mqtt5WebSocketServerTests` gained five tests. Only `ManualTimeProvider` is used with a start timestamp; it now overrides `GetTimestamp` and `TimestampFrequency`. The project has no README.
- Found, not changed here (as before this task): the login check, the SASL steps and the writes of `AUTH` and `CONNACK` are not cut off at the deadline, though ADR-0093 runs `--head-timeout` to `CONNACK`. Filed BL-2273.
- Verified 2026-11-29: build with `-warnaserror` clean, format check clean, fast tests green (31431 passed, 3 skipped), library 100% line and 100% branch, 0 failing members.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. mqtt5, mqtt5s and mqtt5+ws time the reads up to CONNACK and the takeover wait with the first head time left, counted once
