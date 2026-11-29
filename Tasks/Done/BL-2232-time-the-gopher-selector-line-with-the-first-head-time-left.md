---
id: BL-2232
title: Time the Gopher selector line with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Lookup/Surl.Protocol.Gopher.UnitLibrary, Protocols/Lookup/Surl.Protocol.Gopher.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2232 — Time the Gopher selector line with the first head time left

## Goal

The Gopher selector line has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Lookup/Surl.Protocol.Gopher.UnitLibrary/GopherProtocolServer.cs`, lines 140-150 (`ReadSelectorLineAsync`); the remark that the line is timed "from the start of `ServeAsync`" must change. A Gopher connection has one head. Tests: `HeadTimeoutTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete selector line still open one tick before T - S and ended at T - S as a head timeout is today (no reply, noted).
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Gopher.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: one production change. `GopherProtocolServer.ReadSelectorLineAsync` creates its timeout from `context.GetFirstHeadTimeLeft()` instead of `Limits.HeadTimeout`. `GopherUpstreamTestCaseServer` reads through the same method, so it follows; its XML doc says so. No existing timer clamp was there to keep.
- The `/feature` stages were done in the lane's session, without subagents: the change is one line, with no new seam, byte or exit code. No ADR: ADR-0006 Amendment 6 already decides it. No upstream curl measurement: the bytes sent on a head timeout are unchanged (none; fixture `closed-with-no-bytes`).
- Tests (`HeadTimeoutTests`): earlier start (T - S, to the tick), time already spent (ends at once, nothing written, even with the whole line available), infinite head timeout with a start. The first two failed before the change. The existing `null`-start tests are unchanged. `ManualTimeProvider` now overrides `GetTimestamp` and `TimestampFrequency`; `FixedTimeProvider` is never used with a start.
- Gates (2026-11-29): build 0 warnings; fast tests green (Gopher 98 passed); Gopher library 100% line and branch, 59 members, 0 failing, worst CRAP 6; `dotnet format --verify-no-changes` clean on both projects. The project has no README.
- Follow-up BL-2262: the Abstractions docs and the glossary still say no server calls the method; they are outside this task's `touches`.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The Gopher selector line is timed with the first head clock's time left, so a slow TLS handshake shortens it.
