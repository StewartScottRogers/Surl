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
completed:
---
# BL-2251 — Bound the DNS over HTTPS HTTP/2 preface by the first head clock

## Goal

A DNS over HTTPS connection on HTTP/2 whose preface is not complete when the first head clock runs out is closed with no bytes.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Application/Surl.Composition.UnitLibrary/DnsConnectionRoutingProtocolServer.cs`, lines 57-68 (`ServeHttp2Async`), which reads the preface with only the exchange's cancellation; the comment above it must change. DNS over HTTPS on HTTP/1.1 goes through `HttpConnectionReader` (BL-2247) and is not this task. There is no clamp here yet: a time left longer than a timer can wait (`uint.MaxValue` - 1 milliseconds) must be treated as none. A cancellation of the exchange itself behaves as today. Tests: `DnsConnectionRoutingProtocolServerTests.cs`; the project's `SteppingTimeProvider` has no advancing timers, so these tests need a clock that does.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S; at T - S `ServeAsync` returns, nothing was written and the exchange log notes the head timeout.
- [ ] A test shows a client that half-closes, or sends other bytes, before a complete preface is still closed with no bytes, as today.
- [ ] Tests show a `null` start gives T, an infinite head timeout never fires, and a head timeout longer than a timer can wait does not throw.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
