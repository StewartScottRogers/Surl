---
id: BL-2236
title: Time the first Redis command with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary, Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2236 — Time the first Redis command with the first head time left

## Goal

The Redis server's first command has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/DataStore/Surl.Extended.Protocol.Redis.UnitLibrary/RedisServerConnection.cs`, line 31 and lines 58-75. `StartHeadTimeout` serves the first command and every later one, so the two need to be told apart: later commands keep the whole timeout from their first byte (ADR-0106 decision 6). Tests: `RedisServerTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first command still open one tick before T - S and ended at T - S as a head timeout is today (no reply, noted).
- [x] A test shows a later command still gets T, from its first byte.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Redis.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `StartHeadTimeout` takes the duration. The first command passes `context.GetFirstHeadTimeLeft()`,
  later ones `Limits.HeadTimeout`. Redis had no timer-delay clamp, so none was added. No ADR: ADR-0006
  Amendment 6 already decides the behaviour.
- A time left of zero gives an already-cancelled token, so the connection closes at once, as a head timeout does.
- Pipeline: the change is a few lines the task already specifies, so plan, tests and implementation were done
  in the session, with `code-reviewer` as the one delegation (to save tokens). Conformance was skipped:
  upstream curl does not speak `redis`, and no byte or exit code changes.
- Before the change the new tests did not fail cleanly: the run hung on the first one's await and was
  stopped. The timing tests now assert `PendingTimerCount` or `IsCompleted` before awaiting.
- Review: no Must fix; its three doc items are fixed. The serving engine sets no start yet (BL-2246), so
  under `surl` the first command still gets the whole head timeout.
- Gates: `dotnet build -warnaserror` 0 warnings, format clean, fast tests green (Redis 513/513), Redis
  library 100% line and branch, 0 failing members.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The Redis server's first command has only the time the first head clock has left; later commands keep the whole head timeout.
