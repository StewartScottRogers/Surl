---
id: BL-2281
title: Document which CrlfLineReader reads are under which head clock
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2280]
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Documentation/Planning/Decisions]
requirement: NFR-012
created: 2026-11-29
completed:
---
# BL-2281 — Document which CrlfLineReader reads are under which head clock

## Goal

The reader's XML docs, its project's `CLAUDE.md` and ADR-0050's header say which reads are under which clock, true of the code BL-2280 landed.

## Context

Split from BL-2278, whose run timed out. BL-2280 lands `ReadLineUnderLineClockAsync`, `ReadCountedRunUnderLineClockAsync` and `CountedRunReadOutcome` in `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs`, with the XML docs the stash wrote; check those against the code as landed and correct them if BL-2280 changed anything.

The stash named `darkfactory BL-2278 20261129-043753` (find N with `git stash list`) holds drafts of the rest. All three are tracked files; take each with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`, then check every statement against the code:

- `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CLAUDE.md` - a "Which reads are under which clock" list: `ReadLineAsync` and `ReadSaslContinuationAsync` under the line's own clock; the two new reads under the clock of the line last returned; `ReadCountedRunAsync` and `ReadDotStuffedBodyAsync` under none.
- `Documentation/Planning/Decisions/ADR-0050-the-mail-store-and-the-line-machinery-the-mail-servers-share.md` - a header line saying decision 8's reader gained these reads for ADR-0055 Amendment 3 (BL-2278).
- `Documentation/Planning/Decisions/README.md` - ADR-0050's status cell gains the same note.

If a patch no longer applies because a file moved on, write the same statements by hand.

## Acceptance criteria

- [ ] The XML docs and the project's `CLAUDE.md` say which reads are under which clock, and ADR-0050's header says decision 8's reader gained this for ADR-0055 Amendment 3.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Split from BL-2278 (timed out at the run's time limit); takes its stash's documentation.
