---
id: BL-3154
title: Add the truthfulness and process auditors
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-3153]
touches: [Audit/Instructions/Truthfulness.md, Audit/Instructions/Process.md, Audit/Audit.projitems, .claude/agents/audit-truthfulness.md, .claude/agents/audit-process.md, .claude/Claude.projitems, Audit/README.md, Audit/Findings/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3154 — Add the truthfulness and process auditors

## Goal

Auditors exist for whether names and documents are true, and for where the factory wasted work.

## Context

Model: Curl's `Audit/Instructions/Truthfulness.md`, `Process.md` and agents. Rules and report format:
`Audit/Instructions/`. Surl's process evidence is git history, task `## Log` lines, CI runs (`gh run list`) and
`Z:`-independent paths only; there are no shift logs to rely on, since lanes are subagents (root `CLAUDE.md`,
"Dark factory"). Name no fixed machine path.

## Acceptance criteria

- [x] `Truthfulness.md` covers names, doc comments, documents, ADRs, help text and script help.
- [x] `Process.md` states each measure, the command that produces it and the threshold for a finding.
- [x] Both agents have `tools: Read, Grep, Glob, Bash`, never edit and end with the report block.
- [x] No file added here names a fixed machine path.

## Notes

- Audit.projitems and Claude.projitems needed no edit: their globs already take the new files.
- Surl has no scanner or measuring scripts for these two methods, so both give their commands inline; the sampling and measure blocks were run on this tree.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The truthfulness and process auditors and their methods exist.
