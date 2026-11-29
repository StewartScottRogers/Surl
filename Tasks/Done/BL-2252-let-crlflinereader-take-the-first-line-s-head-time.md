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
completed: 2026-11-29
---
# BL-2252 — Let CrlfLineReader take the first line's head time

## Goal

A `CrlfLineReader` can be created with a time for its first line that differs from the head timeout of every later line.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`). A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

Start in `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs`: the constructor (lines 51-64) starts the first line's clock with `limits.HeadTimeout`, and `StartHeadTimeout` (lines 305-311) serves every line. Add a constructor overload that also takes the first line's time; leave the existing constructor's signature and behaviour as they are. The SMTP, IMAP and POP3 servers use the overload in BL-2253, BL-2254 and BL-2255. This replaces the accepted difference in ADR-0050 decision 8.

## Acceptance criteria

- [x] Through the new overload, a test shows an incomplete first line still open one tick before the given time and `HeadTimedOut` at it.
- [x] A test shows a later line of a reader made with the overload still gets the whole head timeout T, from its first byte.
- [x] The existing constructor's signature is unchanged and its head-timeout tests pass unchanged; a test shows `Timeout.InfiniteTimeSpan` as the first line's time never fires.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.LineProtocol.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- New overload `CrlfLineReader(connection, limits, timeProvider, firstLineTimeout)`; the three-argument
  constructor chains to it with `limits.HeadTimeout`. The reader switches to the head timeout only
  after a complete line, so an infinite first-line time never starts a clock on partial reads.
- Choices: zero means the first line times out at once (`GetFirstHeadTimeLeft()` can answer zero);
  a negative, non-infinite time throws `ArgumentOutOfRangeException`; a time longer than the head
  timeout is accepted as given.
- No timer-delay clamp existed in this reader, so none was added; the existing behaviour past the
  timer's maximum is filed as BL-2257.
- No test uses the start timestamp (the reader takes a `TimeSpan`), so no test clock needed
  `GetTimestamp` or `TimestampFrequency`. The project has no README.
- No ADR: ADR-0006 Amendment 6 already decides this. Conformance stage skipped: no option, exit code
  or wire byte changes, and no server calls the overload yet (BL-2253 to BL-2255).
- Gates: build 0 warnings, format clean, fast tests green (583 in `Surl.LineProtocol.UnitTests`),
  library 100% line and branch coverage, worst CRAP 8, no failing member; code review: nothing to fix.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. CrlfLineReader has an overload taking the first line's time; later lines keep the whole head timeout. No server uses it yet (BL-2253 to BL-2255).
