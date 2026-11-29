---
id: BL-2244
title: Decide whether the IMAP head timeout bounds one whole command, as ADR-0055 says
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2254]
touches: [Documentation/Planning/Decisions]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2244 — Decide whether the IMAP head timeout bounds one whole command, as ADR-0055 says

## Goal

ADR-0055 states one rule for how the head timeout bounds an IMAP command with literals, and either the code already does it or the tasks that build it are on the board.

## Context

Found while filing the tasks of ADR-0006 Amendment 6 (2026-11-29), by reading the code; nothing was run.

- ADR-0055 decision 9 says the head timeout "bounds the time to read one command, literals included except `APPEND`'s message", and decision 12's table says "a command not finished within `--head-timeout`". `Application/Surl.Cli.UnitLibrary/AiHelpProse.cs` line 318 says the same.
- The code does otherwise. `Protocols/Mail/Surl.Protocol.Imap.UnitLibrary/ImapCommandReader.cs`: `ReadCommandAsync` reads each line through `CrlfLineReader.ReadLineAsync`, which gives every line its own clock (a later line's from its first byte, stopped when the line is complete); `ReadLiteralBytesAsync` (about line 163) makes a new head-timeout `CancellationTokenSource` for each literal; between a literal and the next line's first byte no head clock runs. The class's XML doc says "each literal under a head timeout of its own". So one command with literals may take several head timeouts.
- Amendment 6 decision 1 leaves what a complete first head is to each protocol's ADR, so this also bears on the first command, which BL-2254 times only for its first line, and on NFR-012 (BL-2243).

Decide by the standing rules (root `CLAUDE.md`, "Decisions"): build the whole-command clock, or amend ADR-0055 to a clock per line and literal. `CrlfLineReader` starts a later line's clock itself and does not expose it, so timing a command from its first byte is likely to need a `Surl.LineProtocol` change too. Cover the first command, later commands, literals, the lines after a literal, `AUTHENTICATE` continuation lines, `APPEND`'s message and the line after it. No behaviour changes in this task.

Stand-in: a test that sets a short `--head-timeout` needs one stated time, on the injected `TimeProvider`, at which a slow command is dropped.

## Acceptance criteria

- [x] A dated amendment of ADR-0055, marked "Decided by Claude under Stewart's delegation", states which clock bounds each of the cases listed in Context, with the alternative rejected and why.
- [x] ADR-0055's header links the amendment, and its row in `Documentation/Planning/Decisions/README.md` mentions it.
- [x] If the code is to change: the build tasks are filed in `Tasks/Backlog` (one library and its tests each, `Surl.LineProtocol` before `Surl.Protocol.Imap`, help text separate), their IDs are in this task's Log, and the amendment says it is not built.
- [x] If the rule is amended to what the code does: a task that corrects the `--aihelp` and manual text is filed with its ID in this task's Log, unless that text is already true. (Does not apply: the rule is kept and the code changes.)
- [x] No file outside `Documentation/` and `Tasks/` changes.

## Notes

- Decision: build the whole-command clock (ADR-0055 Amendment 3). Decisions 9 and 12 stand. A clock
  per line and literal gives no slow-sender bound, since one command can be split into more than a
  thousand parts within `--max-line`. `APPEND`'s message has no head clock; the line after it and
  each `AUTHENTICATE` continuation line keep a clock of their own.
- The help text task is the existing BL-2242, which already covers `--aihelp` and the manual for the
  head timeout; BL-2279 was added to its `depends-on` rather than filing a second task on the same
  paragraphs.
- No separate ADR number: the task asks for an amendment of ADR-0055. No code read beyond what the
  amendment cites; nothing was run, and nothing of upstream curl's was newly measured.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Filed BL-2278 (`Surl.LineProtocol`) and BL-2279 (`Surl.Protocol.Imap`, depends on BL-2278); help text is BL-2242, which now depends on BL-2279.
- 2026-11-29: Doing -> Done. ADR-0055 Amendment 3 decides one head clock bounds a whole IMAP command; build tasks BL-2278 and BL-2279 filed
