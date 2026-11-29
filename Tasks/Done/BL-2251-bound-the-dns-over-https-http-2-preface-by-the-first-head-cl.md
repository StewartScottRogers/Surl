---
id: BL-2251
title: Bound the DNS over HTTPS HTTP/2 preface by the first head clock
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2251 — Bound the DNS over HTTPS HTTP/2 preface by the first head clock

## Goal

A DNS over HTTPS connection on HTTP/2 whose preface is not complete when the first head clock runs out is closed with no bytes.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Application/Surl.Composition.UnitLibrary/DnsConnectionRoutingProtocolServer.cs`, lines 57-68 (`ServeHttp2Async`), which reads the preface with only the exchange's cancellation; the comment above it must change. DNS over HTTPS on HTTP/1.1 goes through `HttpConnectionReader` (BL-2247) and is not this task. There is no clamp here yet: a time left longer than a timer can wait (`uint.MaxValue` - 1 milliseconds) must be treated as none. A cancellation of the exchange itself behaves as today. Tests: `DnsConnectionRoutingProtocolServerTests.cs`; the project's `SteppingTimeProvider` has no advancing timers, so these tests need a clock that does.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S; at T - S `ServeAsync` returns, nothing was written and the exchange log notes the head timeout.
- [x] A test shows a client that half-closes, or sends other bytes, before a complete preface is still closed with no bytes, as today.
- [x] Tests show a `null` start gives T, an infinite head timeout never fires, and a head timeout longer than a timer can wait does not throw.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `ServeHttp2Async` reads the preface under a `CancellationTokenSource` on the exchange's `TimeProvider` for
  `context.GetFirstHeadTimeLeft()`, linked to the exchange's cancellation; the timer is disposed with the preface. The
  catch matches the HTTP server's and the HTTP proxy's. ADR-0006 Amendment 6 already decides the behaviour, so no new
  ADR. No byte Surl sends changed (the connection closes with none), so no upstream curl measurement.
- The clamp is the router's own `LongestTimerDelay` (`uint.MaxValue` - 1 ms): the delay helpers in `Surl.Http2`,
  `Surl.Protocol.Http` and others are internal.
- New test clock `ManualTimeProvider` in `Surl.Composition.UnitTests` (advancing one-shot timers; `GetTimestamp` and
  `TimestampFrequency` move with them). `SteppingTimeProvider` is unchanged and never used with a start timestamp.
- `Http2ConnectionServer` returns, rather than throws, when the exchange is cancelled after the preface; a cancellation
  during the preface still throws `OperationCanceledException`, as before.
- The project has no README; its `CLAUDE.md` DNS over HTTPS bullet says what the head clock covers.
- Verified 2026-11-29: build with `-warnaserror` clean, `dotnet format --verify-no-changes` clean, 31456 fast tests
  passed (987 in `Surl.Composition.UnitTests`), none new in `Integration`; `Measure-CodeQuality.ps1` 100% line, 100%
  branch, 0 failing members, worst CRAP 10. `code-reviewer`: no defects; its two naming and doc remarks are applied.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. A DNS over HTTPS HTTP/2 connection whose preface is not complete when the first head clock runs out is closed with no bytes and an exchange log note.
