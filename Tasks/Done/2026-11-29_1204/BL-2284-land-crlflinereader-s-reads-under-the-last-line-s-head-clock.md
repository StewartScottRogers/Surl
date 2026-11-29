---
id: BL-2284
title: Land CrlfLineReader's reads under the last line's head clock from the BL-2278 stash
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Protocols/Mail/Surl.LineProtocol.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2284 — Land CrlfLineReader's reads under the last line's head clock from the BL-2278 stash

## Goal

A caller of `CrlfLineReader` can read a counted run and further lines under the head clock of the line before them, built, tested and at the quality gates.

## Context

Split from BL-2278, whose run timed out with the work almost done. ADR-0055 Amendment 3 (`Documentation/Planning/Decisions/ADR-0055-how-the-imap-server-answers-upstream-curl.md`) bounds one whole IMAP command by one head clock; `CrlfLineReader` could not, because `TakeLine` disposed the line's clock and `ReadCountedRunAsync` runs under the caller's token alone.

The stash named `darkfactory BL-2278 20261129-043753` (find N with `git stash list`) already holds the code and 20 tests; nothing in it has been built or measured. Take these files, then build, test and close any gap:

- Tracked, take with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`:
  - `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs` - new `ReadLineUnderLineClockAsync` and `ReadCountedRunUnderLineClockAsync`; `EndLineClock` keeps `lastLineClock` (start timestamp and timeout) when `ReadLineAsync` returns a line; `ResumeLastLineClock` makes a `CancellationTokenSource` for the time left (null for an infinite time, throws `InvalidOperationException` before any line); `ReadMoreAsync`/`FillLineAsync` take the clock as a parameter. Its XML doc changes come with it; BL-2285 checks them.
  - `Protocols/Mail/Surl.LineProtocol.UnitTests/ManualTimeProvider.cs` - `TimestampFrequency` and `GetTimestamp` follow the manual clock, so `GetElapsedTime` moves with its timers.
- Untracked, take with `git show "stash@{N}^3:<path>" > <path>`:
  - `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CountedRunReadOutcome.cs` - `RunRead`, `Closed`, `HeadTimedOut`.
  - `Protocols/Mail/Surl.LineProtocol.UnitTests/CrlfLineReaderUnderLineClockTests.cs` - the 20 tests.
  - `Protocols/Mail/Surl.LineProtocol.UnitTests/HandFedConnection.cs` - a test connection fed bytes by hand.

Leave the stash's `Documentation/` and `CLAUDE.md` changes to BL-2285. Existing members keep their signatures and behaviour, so SMTP, POP3 and `APPEND` read as before. Per the amendment: the clock is that of the line last read by `ReadLineAsync` (the first line's time, else the head timeout from that line's first byte); it cuts off a wait for more bytes and does not refuse bytes already buffered; its expiry is an outcome, not an exception; a cancellation of the caller's token still throws `OperationCanceledException`. BL-2266 changes the same file; BL-2279 uses the new members.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

## Acceptance criteria

- [x] A test shows a line, a counted run and a further line read under one clock: still open one tick before T after the first line's first byte and timed out at T, though each part started less than T before; the expiry is a returned outcome.
- [x] A test shows the same for a first line made with `firstLineTimeout` F: the run and the further line time out at F from the reader's creation.
- [x] A test shows the next `ReadLineAsync` after such a sequence starts a new clock with the whole head timeout from its first byte, and that nothing times out between the two while no byte has arrived.
- [x] A test shows bytes already buffered are returned although the clock has ended, and that `Timeout.InfiniteTimeSpan` never fires; the existing `Surl.LineProtocol.UnitTests` tests pass unchanged.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.LineProtocol.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.

## Notes

- The stash was not read: this lane was denied the command that lists it. The code and tests were written
  from this file's Context and ADR-0055 Amendment 3 instead, under the names the Context gives. So
  BL-2285 has no stash XML docs to compare with: the docs in `CrlfLineReader.cs`, `CrlfLineReadOutcome.cs` and
  `CountedRunReadOutcome.cs` were written here, against the code as landed. The stash is left as it was.
- Shape: `lastLineClock` holds the start timestamp and time of the line `ReadLineAsync` last returned;
  each read under it makes and disposes its own `CancellationTokenSource` for the time left. The under-clock
  reads throw `InvalidOperationException` before any line.
- Results (2026-11-29): build 0 warnings; format clean; fast tests 31595 passed, 0 failed, 3 skipped
  (`Surl.LineProtocol.UnitTests` 602); the library is at 100% line and branch coverage, 0 failing members,
  worst CRAP 8. No wire byte changes, so nothing was measured of upstream curl.
- Stand-in: the drop time is exact on the injected `TimeProvider` (a test fake overrides `GetTimestamp`
  and `TimestampFrequency` with its timers). No new store, event or fault.
- Filed BL-2297: from reading the code, a line buffered by a counted run or body read can be returned although
  it is longer than the line limit (older than this task). Added a Context bullet to BL-2266 so its
  too-long-time rule reaches the new reads.

## Log

- 2026-11-29: Created.
- 2026-11-29: Split from BL-2278 (timed out at the run's time limit); takes its stash's code and tests.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. CrlfLineReader reads a counted run and further lines under the last line's head clock, at the quality gates
