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
completed:
---
# BL-2249 — Time the HTTP proxy's HTTP/2 preface with the first head time left

## Goal

The HTTP proxy's HTTP/2 preface read has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.Protocol.HttpProxy.UnitLibrary/HttpProxyExchange.Http2.cs`, lines 58-75 (`ReadPrefaceWithinHeadTimeoutAsync`); the clamp is `TimerDelay` in `HttpProxyExchange.Forwarding.cs`. The proxy's HTTP/1.x head is read by `HttpConnectionReader` (BL-2247). The timeouts for connecting to an origin and reading its response head stay `Limits.HeadTimeout`, and HTTP/2 header blocks keep their own clock (ADR-0081 decision 5). The project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S and, at T - S, closed with no bytes and noted as a head timeout is today.
- [ ] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.HttpProxy.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
