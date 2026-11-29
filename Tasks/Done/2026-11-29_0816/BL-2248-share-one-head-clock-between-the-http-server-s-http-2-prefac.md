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
completed: 2026-11-29
---
# BL-2248 — Share one head clock between the HTTP server's HTTP/2 preface and first head

## Goal

On one connection, the HTTP server's HTTP/2 preface read and the HTTP/1.x head that may follow it together have only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpProtocolServer.cs`, lines 262-316 (`ReadPrefaceWithinHeadTimeoutAsync` and its caller), and `HeadTimeoutDelay.cs`. The amendment replaces the two head timeouts of ADR-0090 decision 1. The HTTP/1.x head after a mismatched preface is read by `HttpConnectionReader`, which takes the time left since BL-2247. HTTP/2 header blocks keep their own clock (ADR-0081 decision 5). The project's `ManualTimeProvider` does not override `GetTimestamp` yet; existing tests are in `HeadTimeoutTests.cs`.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete preface still open one tick before T - S and closed with no bytes at T - S, noted as today.
- [x] A test shows bytes that start like the preface, arriving in parts, followed by an incomplete HTTP/1.1 head, are cut off at T - S in total, answered as a head timeout is today.
- [x] A test shows a later HTTP/1.1 head on the same connection still gets T.
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Change: the preface read (`ReadPrefaceWithinFirstHeadTimeLeftAsync`) times itself with `context.GetFirstHeadTimeLeft()`, through the existing `HeadTimeoutDelay` clamp. `HttpConnectionReader` already does the same for the first HTTP/1.x head (BL-2247), so the two share one clock. No new ADR: ADR-0006 Amendment 6 decides it.
- With a `null` start the preface and the HTTP/1.x head after a mismatch each keep a whole head timeout, as before: Amendment 6 decision 3 says a server handed no start times its first head as before.
- The two-part test passed before the change (the reader already took the time left); it pins the total. The incomplete-preface test failed before the change.
- Pipeline: with a one-line change, plan, tests, implementation and docs were done in the lane's session; review was delegated to `code-reviewer`. Its findings (racy "not yet cut off" assertions, two imprecise doc paragraphs, an unforwarded peek in the new test connection, two names, a missing S >= T test) are all fixed. Conformance stage skipped: no option, exit code or byte changed. The project has no README.
- Edge, left as is: bytes that stop matching the preface in the same instant the clock runs out meet an already cancelled HTTP/1.x read, which closes with no bytes and notes `HeadTimedOutBeforeAnyByte`. The connection is still cut at the deadline; changing it needs `HttpConnectionReader`, outside `touches`.
- Results: build 0 warnings; 31438 fast tests passed (861 in `Surl.Protocol.Http.UnitTests`); library 100% line, 100% branch, 0 failing members.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The HTTP server's HTTP/2 preface read and the first HTTP/1.x head share the first head clock's time left.
