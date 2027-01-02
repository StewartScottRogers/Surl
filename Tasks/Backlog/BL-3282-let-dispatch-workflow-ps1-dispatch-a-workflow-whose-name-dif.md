---
id: BL-3282
title: Let dispatch-workflow.ps1 dispatch a workflow whose name differs from its file name
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [.claude/skills/task-board]
requirement: none
created: 2027-01-02
completed:
---
# BL-3282 — Let dispatch-workflow.ps1 dispatch a workflow whose name differs from its file name

## Goal

dispatch-workflow.ps1 -Workflow hook-compatibility dispatches .github/workflows/hook-compatibility.yml.

## Context

The script strips the extension and hands gh the bare name, which gh matches against the workflow's `name:`. For `hook-compatibility.yml (name: Hook compatibility) it answered `could not find any workflows named hook-compatibility` (BL-3275, 2027-01-02); `gh workflow run hook-compatibility.yml` worked.

## Acceptance criteria

- [ ] Test-BoardScripts.ps1 covers that the script passes gh the workflow file name.

## Notes

## Log

- 2027-01-02: Created.
