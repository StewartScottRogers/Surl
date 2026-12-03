---
id: BL-2339
title: Run ADR-0174 stage 2's libtest cases on Linux CI to record their passing list
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2338]
touches: [Documentation/Conformance]
requirement: none
created: 2026-12-03
completed:
---
# BL-2339 — Run ADR-0174 stage 2's libtest cases on Linux CI to record their passing list

## Goal

A CI run on `linux-x64` with BL-2338's admitted cases has produced their verdicts; `Documentation/Conformance/upstream-test-cases-passing.linux-x64.txt` and `Upstream-Test-Case-Pass-Rate.md` record them, and every stage 2 case that fails on a Surl gap has its own Backlog task.

## Context

Libtests run only on Linux (ADR-0174 decision 4); lanes run on Windows, so the verdicts need a CI
dispatch. `.claude/skills/task-board/SKILL.md` "Waiting on a workflow run": push the shift branch,
then `dispatch-workflow.ps1 -Id BL-2339 -Workflow CI -Ref <shift branch>` (workflow `.github/workflows/ci.yml`,
name `CI`, `workflow_dispatch`), and park the task with
`move -To Blocked -Reason "Waiting for run:<id> (CI)"`; the coordinator returns it to Backlog when
the run completes. Never block it for Stewart.

The `upstream-test-cases` job uploads `upstream-test-case-results-linux-x64` with
`upstream-test-case-results.*.txt`, `upstream-test-case-failures.*.txt` and the run's own
`upstream-test-cases-passing.*.txt` (download with `gh run download <id>`). Stage 1's record in
`Upstream-Test-Case-Pass-Rate.md` (the paragraph on 2402, 2404, 2407 and 2502) shows the form.

## Acceptance criteria

- [ ] The Notes give the CI run's URL, commit, and the stage 2 counts on `linux-x64`: passed, failed, and skipped by reason (`precheck`, `postcheck`, `needs-perl`, `libtest-not-built:<name>`, others).
- [ ] `Documentation/Conformance/upstream-test-cases-passing.linux-x64.txt` gains exactly the stage 2 cases that passed in that run, copied from the run's own passing list, and no line is removed.
- [ ] `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` has a paragraph for stage 2 with the run, the counts and the row changes, and its `linux-x64` table row matches the run.
- [ ] Each failing stage 2 case, or group sharing one cause, has a Backlog task (`-Assignee Claude`) naming the case numbers, the failure reason from the failures file, and the Surl project to fix; their IDs are listed in the Notes.
- [ ] The fast tests pass after the documentation change (`dotnet test --filter "TestCategory!=Integration"`).

## Notes

If the CI job times out with stage 2 admitted, record it, and file a task to split the Linux
upstream-case job or batch stage 2, rather than raising a timeout here.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. Waiting for run:47197043457 (CI)
- 2026-12-03: Blocked -> Backlog. CI run 47197043457 completed (success); verdicts ready to read
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
