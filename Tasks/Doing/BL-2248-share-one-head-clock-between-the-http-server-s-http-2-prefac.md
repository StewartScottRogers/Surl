---
id: BL-2248
title: Share one head clock between the HTTP server's HTTP/2 preface and first head
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245, BL-2247]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2248 — Share one head clock between the HTTP server's HTTP/2 preface and first head

## Goal

On one connection, the HTTP server's HTTP/2 preface read and the HTTP/1.x head that may follow it together have only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpProtocolServer.cs`, lines 262-316 (`ReadPrefaceWithinHeadTimeoutAsync` and its caller), and `HeadTimeoutDelay.cs`. The amendment replaces the two head timeouts of ADR-0090 decision 1. The HTTP/1.x head after a mismatched preface is read by `HttpConnectionReader`, which takes the time left since BL-2247. HTTP/2 header blocks keep their own clock (ADR-0081 decision 5). The project's `ManualTimeProvider` does not override `GetTimestamp` yet; existing tests are in `HeadTimeoutTests.cs`.

## Acceptance criteria

- [ ] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S and closed with no bytes at T - S, noted as today.
- [ ] A test shows bytes that start like the preface, arriving in parts, followed by an incomplete HTTP/1.1 head, are cut off at T - S in total, answered as a head timeout is today.
- [ ] A test shows a later HTTP/1.1 head on the same connection still gets T.
- [ ] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
