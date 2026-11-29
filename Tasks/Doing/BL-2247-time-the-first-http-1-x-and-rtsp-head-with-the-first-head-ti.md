---
id: BL-2247
title: Time the first HTTP/1.x and RTSP head with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Http/Surl.HttpMessage.UnitLibrary, Protocols/Http/Surl.HttpMessage.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2247 — Time the first HTTP/1.x and RTSP head with the first head time left

## Goal

A connection's first HTTP/1.x or RTSP request head has only the time its first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.HttpMessage.UnitLibrary/HttpConnectionReader.cs`, lines 138-160: `ReadNextRequestHeadAsync` uses the time left when `isFirstHead` and `Limits.HeadTimeout` otherwise, both through its `TimerDelay` clamp. Its remark "The first head is timed from this call" must change. The HTTP, HTTP proxy, RTSP and WebSocket servers, `Surl.HttpServing` and `mqtt5+ws` read their heads through it. Tests: `HttpConnectionReaderTests.NextHead.cs` and the project's `ManualTimeProvider`, which does not override `GetTimestamp` yet.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete first head still open one tick before T - S and ended at T - S with the same outcome a head timeout gives today (`HeadTimedOut` or `HeadTimedOutBeforeAnyByte`).
- [ ] A test shows a later head on the same connection still gets T, from its first byte.
- [ ] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.HttpMessage.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
