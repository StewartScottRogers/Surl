---
id: BL-2235
title: Time Kafka's first request and login with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2235 — Time Kafka's first request and login with the first head time left

## Goal

The Kafka broker's first request and, when a login is required, that login have only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Kafka.UnitLibrary/KafkaBrokerConnection.cs`, lines 25-75 (`ServeAsync` and `ReadRequestAsync`). ADR-0105 decisions 5 and 7 put the login under the same clock as the first request, and amendment 6 decision 1 starts it where the engine does. Requests after the head is over have no head timeout. Tests: `KafkaBrokerTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first request still open one tick before T - S and ended at T - S as a head timeout is today (no reply, noted).
- [x] A test with a login required shows an unfinished login ended at T - S, with the login note of today.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Kafka.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: one production change. `KafkaBrokerConnection.ServeAsync` creates the head timer from
  `context.GetFirstHeadTimeLeft()` instead of `Limits.HeadTimeout`. That one timer already covers the first
  request and the login, so both get the time left; later requests still have no head timeout.
- Choice: the time left is read where the timer was already created, after the policy has answered about an
  anonymous caller, so time spent in that check counts against a set start, and with no start the clock starts
  where it did before.
- No timer clamp existed in this server, so none was added. Zero time left gives an already cancelled source,
  which closes at once with the first-request note (tested).
- The pipeline's stages were done in the session, without subagents: the change is a few lines in one library.
  No upstream curl measurement: `kafka` is an extended scheme (ADR-0083), and no byte sent changed.
- Results: the three new tests with a set start failed before the change. After it, `dotnet build` had 0
  warnings, `dotnet format --verify-no-changes` exited 0, the fast tests passed (31387, 3 skipped, 0 failed),
  and the library measured 100% line, 100% branch, 0 failing members, worst CRAP 9.
- The project has no README. `ManualTimeProvider` is the only test clock used with the start timestamp.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. Kafka's first request and required login now have only the time the first head clock has left
