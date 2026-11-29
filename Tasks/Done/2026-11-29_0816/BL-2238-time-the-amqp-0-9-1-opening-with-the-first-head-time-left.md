---
id: BL-2238
title: Time the AMQP 0-9-1 opening with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2238 — Time the AMQP 0-9-1 opening with the first head time left

## Goal

The AMQP 0-9-1 opening, from the protocol header to `connection.open-ok`, has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitLibrary/Amqp0BrokerConnection.cs`, lines 175-190 (`NegotiateWithinHeadTimeoutAsync`; ADR-0112 decision 8). Frames after `connection.open-ok` have no head timeout. Tests: `Amqp0BrokerTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an unfinished opening still open one tick before T - S and ended at T - S as a head timeout is today (no reply, noted).
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Amqp0.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `NegotiateWithinHeadTimeoutAsync` times the opening with `context.GetFirstHeadTimeLeft()` in place of
  `Limits.HeadTimeout`. No clamp existed to keep: the time left is never above the head timeout. ADR-0006
  Amendment 6 already decides the behaviour, so no new ADR.
- A start already T or more old gives a zero delay, an already-cancelled token: the connection closes at once
  with no bytes and the same log note.
- Tests in `Amqp0BrokerTests`: started earlier (S = 12 s, T = 30 s), already run out, and infinite with a start.
  The first two failed before the change. `ManualTimeProvider` now overrides `GetTimestamp` and
  `TimestampFrequency`; it is the project's only test clock.
- The stages were run in the session, since the change is one line; only the review was delegated
  (`code-reviewer`): no Must fix. Its two Should fix wording items are fixed (the exceptions paragraph in
  `Amqp0Broker`'s remarks, and the stale "`surl` does not serve them yet" in the library's `CLAUDE.md`).
- No conformance stage: upstream curl has no AMQP, and no byte sent or option changes, only when the opening
  times out. The project has no README.
- Measured 2026-11-29: line 100%, branch 100%, 0 of 510 members failing.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The AMQP 0-9-1 opening, protocol header to connection.open-ok, has only the time the first head clock has left
