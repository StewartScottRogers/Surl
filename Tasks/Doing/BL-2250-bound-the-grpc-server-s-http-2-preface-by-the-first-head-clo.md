---
id: BL-2250
title: Bound the gRPC server's HTTP/2 preface by the first head clock
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2250 — Bound the gRPC server's HTTP/2 preface by the first head clock

## Goal

A gRPC connection whose HTTP/2 preface is not complete when the first head clock runs out is closed with no bytes.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.Extended.Protocol.Grpc.UnitLibrary/GrpcProtocolServer.cs`, lines 47-65: `ServeAsync` reads the preface with only the exchange's cancellation. There is no clamp here yet: a time left longer than a timer can wait (`uint.MaxValue` - 1 milliseconds) must be treated as none, as `HeadTimeoutDelay.For` in `Surl.Protocol.Http` does (do not reference that project). A cancellation of the exchange itself behaves as today. The test project's `ShortTimersOnlyTimeProvider.cs` only fires timers due within 1 ms, so these tests need a clock whose timers and timestamps a test advances.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S; at T - S `ServeAsync` returns, nothing was written and the exchange log notes the head timeout.
- [ ] A test shows a client that half-closes before a complete preface still gets `GOAWAY` `PROTOCOL_ERROR`, as today.
- [ ] Tests show a `null` start gives T, an infinite head timeout never fires, and a head timeout longer than a timer can wait does not throw.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Grpc.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
