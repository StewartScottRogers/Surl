---
id: BL-2237
title: Time the STOMP CONNECT with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2237 — Time the STOMP CONNECT with the first head time left

## Goal

The STOMP `CONNECT` frame has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary/StompServerConnection.cs`, lines 93-110 (`ConnectWithinHeadTimeoutAsync`). Later frames have no head timeout. The project's `ManualTimeProvider` does not override `GetTimestamp` yet; the existing tests are `StompServerConnectionTests.cs`.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete `CONNECT` still open one tick before T - S and ended at T - S as a head timeout is today (closed with no bytes, noted).
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Stomp.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Change: `StompServerConnection.ConnectWithinHeadTimeoutAsync` creates its timeout from `context.GetFirstHeadTimeLeft()` instead of `Limits.HeadTimeout`. There was no timer clamp to keep. A spent clock gives an already-cancelled source, so the connection closes at once. No new `SurlExitCode`, reply bytes, store, event or fault.
- Tests: three in `StompServerConnectionTests.FirstHeadClock.cs` (running, spent, infinite); the two that expect the shorter time failed before the change. `ManualTimeProvider` now overrides `GetTimestamp` and `TimestampFrequency`.
- Results (2026-11-29): build 0 warnings; format check clean; fast tests 31429 passed in 83 assemblies; STOMP library 100% line, 100% branch, 0 failing members, worst CRAP 8.
- Stages: the change is one line, so plan, tests, implementation and docs were done in the session without a delegation each; the review went to `code-reviewer` (no must-fix; its `CLAUDE.md` wording fix is applied). Conformance audit skipped: no bytes change, and upstream curl has no `stomp` (ADR-0083). No project README exists.
- The serving engine does not set `FirstHeadClockStartTimestamp` yet (BL-2246), so until it does the `CONNECT` keeps the whole head timeout in `surl`.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The STOMP CONNECT has only the time the first head clock has left.
