---
id: BL-2252
title: Let CrlfLineReader take the first line's head time
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Protocols/Mail/Surl.LineProtocol.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2252 — Let CrlfLineReader take the first line's head time

## Goal

A `CrlfLineReader` can be created with a time for its first line that differs from the head timeout of every later line.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs`: the constructor (lines 51-64) starts the first line's clock with `limits.HeadTimeout`, and `StartHeadTimeout` (lines 305-311) serves every line. Add a constructor overload that also takes the first line's time; leave the existing constructor's signature and behaviour as they are. The SMTP, IMAP and POP3 servers use the overload in BL-2253, BL-2254 and BL-2255. This replaces the accepted difference in ADR-0050 decision 8.

## Acceptance criteria

- [ ] Through the new overload, a test shows an incomplete first line still open one tick before the given time and `HeadTimedOut` at it.
- [ ] A test shows a later line of a reader made with the overload still gets the whole head timeout T, from its first byte.
- [ ] The existing constructor's signature is unchanged and its head-timeout tests pass unchanged; a test shows `Timeout.InfiniteTimeSpan` as the first line's time never fires.
- [ ] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.LineProtocol.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [ ] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
