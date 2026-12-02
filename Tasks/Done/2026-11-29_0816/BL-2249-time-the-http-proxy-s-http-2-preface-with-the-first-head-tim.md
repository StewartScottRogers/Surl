---
id: BL-2249
title: Time the HTTP proxy's HTTP/2 preface with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245, BL-2247]
touches: [Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary, Protocols/Http/Surl.Protocol.HttpProxy.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2249 — Time the HTTP proxy's HTTP/2 preface with the first head time left

## Goal

The HTTP proxy's HTTP/2 preface read has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary/HttpProxyExchange.Http2.cs`, lines 58-75 (`ReadPrefaceWithinHeadTimeoutAsync`); the clamp is `TimerDelay` in `HttpProxyExchange.Forwarding.cs`. The proxy's HTTP/1.x head is read by `HttpConnectionReader` (BL-2247). The timeouts for connecting to an origin and reading its response head stay `Limits.HeadTimeout`, and HTTP/2 header blocks keep their own clock (ADR-0081 decision 5). The project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S and, at T - S, closed with no bytes and noted as a head timeout is today.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.HttpProxy.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `ReadPrefaceWithinHeadTimeoutAsync` times the preface with
  `TimerDelay(context.GetFirstHeadTimeLeft())`; nothing else changes (ADR-0006 Amendment 6
  already decides it, so no new ADR). The feature stages were run in the lane's own session, not
  by delegation, as the change is one line and the task is its plan. No byte `surl` sends
  changed, so nothing was measured with upstream curl and no conformance run was made.
- Tests first: the two new start-set tests hung against the old code (the preface got a whole
  head timeout) and pass after it. A third case shows a start with nothing left closes with 0
  bytes read. The never-fires test has an infinite row and a 60-day row, past what a timer waits.
- The only test clock used with the start is the project's `ManualTimeProvider`, which now
  overrides `GetTimestamp` and `TimestampFrequency`. The project has no README.
- Results: build 0 warnings, format clean, fast tests green (proxy 532), coverage 100% line and
  branch, 0 failing members, worst CRAP 10. The first `Measure-CodeQuality.ps1` run stopped on a
  `dotnet test` exit code 1 after the proxy's tests had passed; the failing test's name was not
  captured, and the rerun with the same sources passed.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The HTTP proxy's HTTP/2 preface has only the time the first head clock has left.
