---
id: BL-2279
title: Bound a whole IMAP command by one head clock
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2284]
touches: [Protocols/Mail/Surl.Protocol.Imap.UnitLibrary, Protocols/Mail/Surl.Protocol.Imap.UnitTests, Documentation/Planning/Decisions]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2279 — Bound a whole IMAP command by one head clock

## Goal

The IMAP server drops a command whose last byte has not arrived one head timeout after its clock started, however many lines and literals it has.

## Context

ADR-0055 Amendment 3 (`Documentation/Planning/Decisions/ADR-0055-how-the-imap-server-answers-upstream-curl.md`) states the rule case by case; build it as written. BL-2284 gives `CrlfLineReader` the reads under one clock (split from BL-2278).

Start in `Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapCommandReader.cs`: `ReadCommandAsync` reads each line with `ReadLineAsync` (a clock per line), and `ReadLiteralBytesAsync` makes a head-timeout `CancellationTokenSource` per literal. `ReadAppendMessageAsync` (the message, then the line after it) and the `AUTHENTICATE` continuation reads in `ImapSession.Authentication.cs` keep their behaviour. A timed-out command is answered `* BYE surl Timeout waiting for a command, closing`, as now. No byte curl 8.21.0 sends or reads changes: it sends no literal but `APPEND`'s message (ADR-0055, "What upstream curl 8.21.0 does").

Stand-in: a test that sets a short `--head-timeout` T sees a slow command dropped at S + T on the instance's `TimeProvider`, S being the command's first byte, or the connection's head clock start for the first command. No new store, event or fault.

## Acceptance criteria

- [x] A test shows a later command with two literals, each part arriving less than T after the one before, answered with the `* BYE` at T after the command's first byte and still open one tick before; a second shows the same while the server waits for the line after a literal.
- [x] A test shows a first command with a literal cut off at `ExchangeContext.GetFirstHeadTimeLeft()`, not at a later time.
- [x] Tests show `APPEND`'s message read longer than T without a drop, the line after it given a whole T from its first byte, and each `AUTHENTICATE` continuation line given a whole T from its first byte.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Protocol.Imap.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs of `ImapCommandReader` and `ImapProtocolServer` and the "Head clocks" paragraph of the project's `CLAUDE.md` say what the code does, none naming a clock per literal or an open BL-2244 question.
- [x] ADR-0055 Amendment 3, its header line and its row in `Documentation/Planning/Decisions/README.md` no longer say it is not built.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Depends on BL-2284 instead of BL-2278, which was split into BL-2284 and BL-2285.
- 2026-11-29: Backlog -> Doing.
- 2026-12-02: Doing -> Done. One head clock bounds a whole IMAP command; 857 Imap tests green, 0 failing quality members
