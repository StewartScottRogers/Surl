---
id: BL-2233
title: Time the MQTT first packet with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Protocol.Mqtt.UnitLibrary, Protocols/Messaging/Surl.Protocol.Mqtt.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2233 — Time the MQTT first packet with the first head time left

## Goal

The MQTT 3.1.1 server's first packet has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Protocol.Mqtt.UnitLibrary/MqttProtocolServer.cs`, lines 206-225 (`ReadFirstPacketAsync`); the remark that `CONNECT` is timed from "the start of `ServeAsync`" must change. Later packets have no head timeout. Tests: `HeadTimeoutTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first packet still open one tick before T - S and ended at T - S as a head timeout is today (no reply, noted).
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Mqtt.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: ADR-0006 Amendment 6 decides the behaviour, so no new ADR. `ReadFirstPacketAsync` times
  the `CONNECT` with `context.GetFirstHeadTimeLeft()`. The server had no timer clamp to keep.
- The `/feature` stages ran in the session without subagents (a three-line production change). No
  separate reviewer ran. No byte Surl sends changed, so nothing was measured from upstream curl.
- Tests (`HeadTimeoutTests`): the start 12 s old, the start already a whole head timeout old (ends
  with the clock not moved), and an infinite head timeout with a start. The first two failed before
  the change. `ManualTimeProvider` now overrides `GetTimestamp` and `TimestampFrequency`;
  `HookedTimeProvider` is never used with a start. The project has no README.
- Results: build 0 warnings; fast tests 31364 passed, 3 skipped, 83 assemblies; MQTT library 100%
  line and branch coverage, 0 failing members, worst CRAP 9.
- `surl` sets no start until BL-2246, so its behaviour is unchanged until then.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The MQTT 3.1.1 server's first packet has only the time the first head clock has left.
