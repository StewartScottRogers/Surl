---
id: BL-2234
title: Time the SMB negotiate with the first head time left
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Smb.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2234 — Time the SMB negotiate with the first head time left

## Goal

The SMB negotiate has only the time the first head clock has left.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/FileTransfer/Surl.Protocol.Smb.UnitLibrary/SmbExchange.cs`, lines 62-80 (`ReadFirstMessageAsync`); a keep-alive still does not stop the clock. Later messages have no head timeout. Tests: `SmbLimitTests.cs`; the project's `ManualTimeProvider` does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] A test with a start S old (S < T) shows an incomplete negotiate still open one tick before T - S and ended at T - S as a head timeout is today (noted as `SMB connection closed: head timeout`).
- [x] With a `null` start the existing head-timeout tests pass unchanged, and a test shows an infinite head timeout never fires with a start set.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smb.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- Plan: `SmbExchange.ReadFirstMessageAsync` times the first read with `context.GetFirstHeadTimeLeft()` on `context.TimeProvider` instead of the whole `Limits.HeadTimeout`. SMB had no clamp on the timer delay, so none was added. No new exit code, bytes, option or ADR: ADR-0006 Amendment 6 already decides the behaviour, so no conformance run was needed.
- Stages: the change is one production line, so plan, tests, implementation and documents were done in the lane session rather than delegated (token saving); the review was delegated to `code-reviewer`. Its three must-fix items (docs said the clock stops at the negotiate; two tests did not pin the timer) and the spent-clock test's missing negotiate bytes are fixed.
- Tests seen failing before the change: the two that time the negotiate with a start set. The infinite-timeout test passed before it, as a guard. Existing tests are unchanged.
- The head clock stops at the first frame that is not a keep-alive, negotiate or not (behaviour older than this task, now stated in the docs): filed BL-2266.
- Results: `dotnet build` 0 warnings; all fast tests green (SMB 229); `dotnet format --verify-no-changes` clean on the SMB projects; `Measure-CodeQuality.ps1 -Library Surl.Protocol.Smb.UnitLibrary` line 100, branch 100, 0 failing members, worst CRAP 8.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The SMB negotiate is timed with the first head time left.
