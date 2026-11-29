---
id: BL-2247
title: Time the first HTTP/1.x and RTSP head with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Http/Surl.HttpMessage.UnitLibrary, Protocols/Http/Surl.HttpMessage.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ExchangeContext.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/CLAUDE.md, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ExchangeLimits.cs, Documentation/Wiki/Glossary.md]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2247 — Time the first HTTP/1.x and RTSP head with the first head time left

## Goal

A connection's first HTTP/1.x or RTSP request head has only the time its first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.HttpMessage.UnitLibrary/HttpConnectionReader.cs`, lines 138-160: `ReadNextRequestHeadAsync` uses the time left when `isFirstHead` and `Limits.HeadTimeout` otherwise, both through its `TimerDelay` clamp. Its remark "The first head is timed from this call" must change. The HTTP, HTTP proxy, RTSP and WebSocket servers, `Surl.HttpServing` and `mqtt5+ws` read their heads through it. Tests: `HttpConnectionReaderTests.NextHead.cs` and the project's `ManualTimeProvider`, which does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete first head still open one tick before T - S and ended at T - S with the same outcome a head timeout gives today (`HeadTimedOut` or `HeadTimedOutBeforeAnyByte`).
- [x] A test shows a later head on the same connection still gets T, from its first byte.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.HttpMessage.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Delivered 2026-11-29. `ReadNextRequestHeadAsync` times the first head with `context.GetFirstHeadTimeLeft()`
  and later ones with `Limits.HeadTimeout`, both through `TimerDelay`. With no time left the read ends at once.
- Pipeline choice: the change is two production lines, so the session did the plan, tests, implementation and
  docs itself and delegated only the review (`code-reviewer`), to save tokens. Its two findings (stale "no
  server reads the time left yet" in `ExchangeLimits.cs` and the glossary) are fixed.
- Conformance audit skipped: no option, exit code or byte changes, only when a first head is cut off, as
  ADR-0006 Amendment 6 decided. No new ADR.
- `touches` widened with `ExchangeContext.cs`, `ExchangeLimits.cs` and `CLAUDE.md` of
  `Surl.Protocol.Abstractions.UnitLibrary`, and the glossary: each said no server uses the time left, which
  this change made false. Comment and prose only; no task in `Doing` named any of them. The new wording
  ("not every server") stays true while the remaining adoption tasks land.
- Tests: the new tests hung before the change (the reader waited the whole head timeout) and pass after it.
  `ManualTimeProvider` now overrides `GetTimestamp` and `TimestampFrequency`. All fast test projects passed
  (`Surl.HttpMessage.UnitTests` 280 of 280); `Measure-CodeQuality.ps1 -Library Surl.HttpMessage.UnitLibrary`
  reported 0 failing members. The library has no README.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A connection's first HTTP/1.x or RTSP request head has only the time its first head clock has left; later heads keep the whole head timeout.
