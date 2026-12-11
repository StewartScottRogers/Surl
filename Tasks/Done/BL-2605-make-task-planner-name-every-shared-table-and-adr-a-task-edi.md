---
id: BL-2605
title: Make task-planner name every shared table and ADR a task edits in touches
priority: Normal
assignee: Claude
pipeline: docs
depends-on: [BL-2603]
touches: [.claude/agents/task-planner.md, .claude/skills/task-board/SKILL.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2605 — Make task-planner name every shared table and ADR a task edits in touches

## Goal

A task that edits a shared table, shared test file or an ADR names it in touches, so two such tasks never run together.

## Context

ADR-0202 Amendment 1 (BL-2603): seven NFR-019 lanes each edited the KnownHits table in PeerDisclosureSourceScanTests.cs, PeerDisclosureCoverageTests.cs and ADR-0207, because their touches named different projects. At least nine rebase conflicts on those files each forced an abort, a release and a fresh wait. Add the rule to .claude/agents/task-planner.md and to the 'touches is exact and small' list in .claude/skills/task-board/SKILL.md.

## Acceptance criteria

- [x] task-planner.md and SKILL.md each state: a table, registry or ADR several tasks add rows or amendments to is named by exact path in every such task's touches.
- [x] The rule names PeerDisclosureCoverageTests.cs, the KnownHits table and ADR-0207 as the worked example.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. task-planner.md and SKILL.md rule 4 name shared tables, registries and ADRs in touches
