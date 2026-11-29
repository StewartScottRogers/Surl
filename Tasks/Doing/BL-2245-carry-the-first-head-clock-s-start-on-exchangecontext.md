---
id: BL-2245
title: Carry the first head clock's start on ExchangeContext
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2158]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests, Documentation/Wiki/Glossary.md]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2245 — Carry the first head clock's start on ExchangeContext

## Goal

`ExchangeContext` carries when the first head clock started and answers how long the first head has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault: this carries elapsed time for an existing limit.

Start in `Foundation/Surl.Protocol.Abstractions.UnitLibrary/ExchangeContext.cs` and `ExchangeLimits.cs`. Decision 3 adds to `ExchangeContext`:

- `long? FirstHeadClockStartTimestamp`, init-only, the `TimeProvider.GetTimestamp()` value at which the clock started, `null` by default;
- `TimeSpan GetFirstHeadTimeLeft()`: `Timeout.InfiniteTimeSpan` when the head timeout is that; the whole head timeout when the property is `null`; otherwise the head timeout less `TimeProvider.GetElapsedTime(FirstHeadClockStartTimestamp)`, never less than zero.

The test project's only test clock is `NeverFiringTimeProvider`, so the elapsed-time tests need one of their own. Nothing sets the property until BL-2246 and no server reads it until the later tasks, so the XML docs and the glossary write what is not yet built as intent.

## Acceptance criteria

- [ ] `ExchangeContext` has the two members as decision 3 words them, and no existing signature changes.
- [ ] Tests cover an infinite head timeout with a start set (infinite), a `null` start (T, the head timeout), part of T elapsed (S elapsed gives T - S) and more than T elapsed (zero).
- [ ] The "head timeout" row of `Documentation/Wiki/Glossary.md` names both members and says what the clock covers: on a new connection the implicit-TLS handshake and the first head; an in-protocol TLS upgrade has a head timeout of its own.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Abstractions.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where they speak of the head timeout, say what the clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
