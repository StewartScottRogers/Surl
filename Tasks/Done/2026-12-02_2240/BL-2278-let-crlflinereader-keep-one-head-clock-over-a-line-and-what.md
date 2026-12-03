---
id: BL-2278
title: Let CrlfLineReader keep one head clock over a line and what follows it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Protocols/Mail/Surl.LineProtocol.UnitTests]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2278 — Let CrlfLineReader keep one head clock over a line and what follows it

## Goal

A caller of `CrlfLineReader` can read a counted run and further lines under the head clock of the line before them.

## Context

ADR-0055 Amendment 3 (`Documentation/Planning/Decisions/ADR-0055-how-the-imap-server-answers-upstream-curl.md`) bounds one whole IMAP command by one head clock. `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs` cannot do that now: `TakeLine` disposes the line's clock, `ReadLineAsync` starts a new one for the next line, and `ReadCountedRunAsync` runs under the caller's token alone. A caller cannot time it from outside, because the reader does not say when a later line's first byte arrived.

Add members; leave the existing ones' signatures and behaviour as they are, so SMTP, POP3 and `APPEND`'s message read as before. The names are this task's to choose. BL-2279 uses the new members. BL-2266 changes the same file.

Per the amendment: the clock is the one of the line last read by `ReadLineAsync` (the first line's time, else the head timeout from that line's first byte). It cuts off a wait for more bytes and does not refuse bytes already buffered. Its expiry is an outcome, not an exception, for a run as for a line. A cancellation of the caller's token still throws `OperationCanceledException`.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`. No new store, event or fault.

## Acceptance criteria

- [x] A test shows a line, a counted run and a further line read under one clock: still open one tick before T after the first line's first byte and timed out at T, though each part started less than T before; the expiry is a returned outcome.
- [x] A test shows the same for a first line made with `firstLineTimeout` F: the run and the further line time out at F from the reader's creation.
- [x] A test shows the next `ReadLineAsync` after such a sequence starts a new clock with the whole head timeout from its first byte, and that nothing times out between the two while no byte has arrived.
- [x] A test shows bytes already buffered are returned although the clock has ended, and that `Timeout.InfiniteTimeSpan` never fires; the existing `Surl.LineProtocol.UnitTests` tests pass unchanged.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.LineProtocol.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs and the project's `CLAUDE.md` say which reads are under which clock, and ADR-0050's header says decision 8's reader gained this for ADR-0055 Amendment 3.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Deferred. Split into BL-2284, BL-2285 (timed out at the run's time limit)
- 2026-12-02: Deferred -> Done. Closed by its parts, all Done: BL-2284, BL-2285
