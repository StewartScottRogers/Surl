---
id: BL-2285
title: Document which CrlfLineReader reads are under which head clock
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2284]
touches: [Protocols/Mail/Surl.LineProtocol.UnitLibrary, Documentation/Planning/Decisions]
requirement: NFR-012
created: 2026-11-29
completed: 2026-12-02
---
# BL-2285 — Document which CrlfLineReader reads are under which head clock

## Goal

The reader's XML docs, its project's `CLAUDE.md` and ADR-0050's header say which reads are under which clock, true of the code BL-2284 landed.

## Context

Split from BL-2278, whose run timed out. BL-2284 lands `ReadLineUnderLineClockAsync`, `ReadCountedRunUnderLineClockAsync` and `CountedRunReadOutcome` in `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CrlfLineReader.cs`, with the XML docs the stash wrote; check those against the code as landed and correct them if BL-2284 changed anything.

The stash named `darkfactory BL-2278 20261129-043753` (find N with `git stash list`) holds drafts of the rest. All three are tracked files; take each with `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`, then check every statement against the code:

- `Protocols/Mail/Surl.LineProtocol.UnitLibrary/CLAUDE.md` - a "Which reads are under which clock" list: `ReadLineAsync` and `ReadSaslContinuationAsync` under the line's own clock; the two new reads under the clock of the line last returned; `ReadCountedRunAsync` and `ReadDotStuffedBodyAsync` under none.
- `Documentation/Planning/Decisions/ADR-0050-the-mail-store-and-the-line-machinery-the-mail-servers-share.md` - a header line saying decision 8's reader gained these reads for ADR-0055 Amendment 3 (BL-2278).
- `Documentation/Planning/Decisions/README.md` - ADR-0050's status cell gains the same note.

If a patch no longer applies because a file moved on, write the same statements by hand.

## Acceptance criteria

- [x] The XML docs and the project's `CLAUDE.md` say which reads are under which clock, and ADR-0050's header says decision 8's reader gained this for ADR-0055 Amendment 3.

## Notes

XML docs on CrlfLineReader checked against the code as BL-2284 landed: already accurate, unchanged. The stash is unreadable from a lane, so CLAUDE.md list, ADR-0050 header and README cell were written by hand from the code.

## Log

- 2026-11-29: Created.
- 2026-11-29: Split from BL-2278 (timed out at the run's time limit); takes its stash's documentation.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. CrlfLineReader read-to-clock mapping documented in CLAUDE.md, ADR-0050 header and decisions README
