---
id: BL-3174
title: Say in Audit/Findings/README.md that the audit-office skill runs an audit
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Audit/Findings/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3174 — Say in Audit/Findings/README.md that the audit-office skill runs an audit

## Goal

`Audit/Findings/README.md` no longer says the skill that runs an audit is not built.

## Context

BL-3158 added `.claude/skills/audit-office/SKILL.md`; its `touches` did not name `Audit/Findings/README.md`, whose second paragraph still says the skill is not yet built.

## Acceptance criteria

- [x] `Audit/Findings/README.md` names the `audit-office` skill and says nothing of it being unbuilt.

## Notes

Done directly by the lane (no subagents). Docs only, no `.cs` or project file, so `/verify` was not run.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. Audit/Findings/README.md names the audit-office skill
