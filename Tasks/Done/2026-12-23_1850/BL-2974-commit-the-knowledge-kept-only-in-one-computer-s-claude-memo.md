---
id: BL-2974
title: Commit the knowledge kept only in one computer's Claude memory
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [CLAUDE.md, Documentation/Wiki, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2974 — Commit the knowledge kept only in one computer's Claude memory

## Goal

A clone holds the standing choices, release steps and traps a session needs, and the rule that they stay there.

## Context

Stewart, 2026-12-23: the repository must be workable from any computer, and old computers retired (ADR-0231). Until now these were only in Claude's memory folder in one Windows profile.

## Acceptance criteria

- [x] `CLAUDE.md` states the rule and names `Documentation/Wiki/Running-The-Repository.md`.
- [x] ADR-0231 records the decision, and the ADR index and the wiki home list both pages.
- [x] The page holds no secret, account name or personal path.

## Notes

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Doing -> Done. Rule, ADR-0231 and the running page are in the repository
