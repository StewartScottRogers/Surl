---
id: BL-3144
title: Release accepted audit findings as tasks from a GitHub Actions workflow
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3143]
touches: [.github/workflows/release-approved-findings.yml, Audit/Findings/README.md, Documentation/Planning/Decisions/ADR-0243-surls-audit-and-gap-offices.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3144 — Release accepted audit findings as tasks from a GitHub Actions workflow

## Goal

A `workflow_dispatch` run files the accepted findings' tasks on `factory/phase-1` and records them on `audit`.

## Context

Copy Curl's `.github/workflows/release-approved-findings.yml`, with `factory/phase-1` for `work/dark-factory`,
BL-3143's script and its parameters, and without the pull request step (ADR-0243: `audit` is never merged). No
force push. Check out the action version Surl's other workflows use. GitHub dispatches only a workflow present on
`master`, so it works from the page once the coordinator's usual merge carries it there. A push made with
`GITHUB_TOKEN` starts no other workflow.

## Acceptance criteria

- [x] Input `findings` accepts comma-separated `AF-####` IDs or empty, and refuses anything else before any change.
- [x] A `-WhatIf` preview is written to the job summary before filing.
- [x] New task files are rebased on `factory/phase-1`, run through `task-board.ps1 dedupe` and pushed, with three tries.
- [x] The findings' `task` lines, with renumbered IDs rewritten, are then pushed to `audit`; if the task push failed, no finding changes.
- [x] With nothing to release the run succeeds and pushes nothing; the YAML parses.

## Notes

- The script runs from the `factory/phase-1` checkout with `-FindingsFolder` and `-BoardRoot`; `audit`'s copy is not used.
- Verified by parsing the YAML and running the three `run` steps against throwaway local remotes: nothing to release,
  a bad input, one accepted finding, a task ID taken meanwhile (renumbered in the finding), and a refused task push
  (no finding changed). Not dispatched on GitHub: that needs the workflow on `master`.
- `Audit/Findings/README.md` and ADR-0243 now say what the script does: `tasks` ends with the ID `task` names.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. A workflow_dispatch run files accepted findings' tasks on factory/phase-1 and records them on audit; startable once it reaches master.
