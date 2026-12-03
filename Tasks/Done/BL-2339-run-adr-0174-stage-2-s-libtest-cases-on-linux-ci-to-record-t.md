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
completed: 2026-12-03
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

- [x] The Notes give the CI run's URL, commit, and the stage 2 counts on `linux-x64`: passed, failed, and skipped by reason (`precheck`, `postcheck`, `needs-perl`, `libtest-not-built:<name>`, others).
- [x] `Documentation/Conformance/upstream-test-cases-passing.linux-x64.txt` gains exactly the stage 2 cases that passed in that run, copied from the run's own passing list, and no line is removed.
- [x] `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` has a paragraph for stage 2 with the run, the counts and the row changes, and its `linux-x64` table row matches the run.
- [x] Each failing stage 2 case, or group sharing one cause, has a Backlog task (`-Assignee Claude`) naming the case numbers, the failure reason from the failures file, and the Surl project to fix; their IDs are listed in the Notes.
- [x] The fast tests pass after the documentation change (`dotnet test --filter "TestCategory!=Integration"`).

## Notes

Done 2026-12-03: CI run 47197043457 (https://github.com/StewartScottRogers/Surl/actions/runs/47197043457), commit 87e7024b, `linux-x64`: 2,013 total, 1,414 passed (88 new), 83 failed (66 data, 11 protocol, 3 stdout, 2 errorcode, 1 timeout), 516 skipped (libtest 116, no-server-half 88, unittest 81, debug-build 44, test-server-choice 34, feature-missing 59, servercmd-unsupported:upgrade 27, perl-command 27, disabled-upstream 14, precheck 12, postcheck 9, unparsable 4, strippart-unsupported 1). No `libtest-not-built` skips. Follow-up Backlog tasks: BL-2359 (64 cases with empty libtest stdout), BL-2360 (protocol request differences), BL-2361 (exit code, stdout, Date), BL-2362 (case 1533 timeout). Cases 613 and 614 also fail on Linux but are not libtest cases (BL-2331 and BL-2334 cover them).

If the CI job times out with stage 2 admitted, record it, and file a task to split the Linux
upstream-case job or batch stage 2, rather than raising a timeout here.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. Waiting for run:47197043457 (CI)
- 2026-12-03: Blocked -> Backlog. CI run 47197043457 completed (success); verdicts ready to read
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Linux stage 2 verdicts recorded: 1,414 passed (88 new), 83 failed with follow-ups BL-2359 to BL-2362
