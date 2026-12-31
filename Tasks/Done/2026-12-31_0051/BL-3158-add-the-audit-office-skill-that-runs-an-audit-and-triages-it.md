---
id: BL-3158
title: Add the audit office skill that runs an audit and triages its findings
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-3156, BL-3157]
touches: [.claude/skills/audit-office/SKILL.md, Audit/README.md, .claude/Claude.projitems]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3158 — Add the audit office skill that runs an audit and triages its findings

## Goal

An interactive session can run an audit end to end from the skill.

## Context

Model: Curl's `.claude/skills/audit-office/SKILL.md`, without herdr, `RunAudit` or a standing accept (ADR-0243):
the session makes the worktrees, starts the seeder and auditors with the Agent tool within the lane and memory
limits in root `CLAUDE.md`, runs `Write-AuditFindings.ps1`, and commits and pushes the `audit` branch.

## Acceptance criteria

- [x] The skill states each step in order with its exact command, and that lanes never run it.
- [x] It states that only Stewart accepts or rejects, and how accepted findings become tasks (page button or script).
- [x] It states when an audit is due.
- [x] `Audit/README.md` maps every file in `Audit/` and names the skill.

## Notes

- The skill is `.claude/skills/audit-office/SKILL.md`; `.claude/Claude.projitems` needed no edit, its `**\*.md` glob takes it in. Its commands were checked against the scripts' parameters; no audit was run.
- The stale "not yet built" sentence in `Audit/Findings/README.md` is outside `touches`: filed as BL-3174.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. The audit-office skill runs an audit end to end and Audit/README.md maps the folder
