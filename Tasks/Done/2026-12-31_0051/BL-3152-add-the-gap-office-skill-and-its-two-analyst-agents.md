---
id: BL-3152
title: Add the gap office skill and its two analyst agents
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-3151]
touches: [.claude/skills/gap-office/SKILL.md, .claude/agents/gap-behaviour.md, .claude/agents/gap-protocols.md, Gap/Instructions, Gap/README.md, Gap/Gap.projitems, .claude/Claude.projitems]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3152 — Add the gap office skill and its two analyst agents

## Goal

An interactive session can run a gap analysis from the skill: measure, analyse, write findings, file tasks.

## Context

Model: Curl's `.claude/skills/gap-office/SKILL.md`, `.claude/agents/gap-behaviour.md`, `gap-protocols.md` and
`Gap/Instructions/`. Surl's steps are those of ADR-0243 and the scripts of BL-3149, BL-3150 and BL-3151.
Analysts are read-only and end with one JSON report block. The oracle is the pinned upstream curl only (ADR-0003).

## Acceptance criteria

- [x] The skill states each step in order with its exact command, who may run it (never a lane) and how a finding closes.
- [x] Each agent has `tools: Read, Grep, Glob, Bash`, never edits, and names its method file in `Gap/Instructions`.
- [x] `Gap/Instructions` states the report block format `Write-GapFindings.ps1` reads, matching its code.
- [x] `Gap/README.md` describes running it and `.claude/Claude.projitems` lists the new files if it lists their folders.

## Notes

- Gap.projitems and Claude.projitems need no change: their globs take the new files.
- Checked in dry runs on this worktree: RunGapAnalysis -DryRun -SkipMeasurement, Write-GapFindings -DryRun with and without -ReportPath, New-TasksFromGaps -WhatIf, task-board capacity. No finding or task was written.
- The skill has the filer add touches to each gap task before landing it (BL-3151): with none it runs alone and stalls other lanes.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The gap office skill, the gap-behaviour and gap-protocols analysts and Gap/Instructions let the coordinating session run a gap analysis
