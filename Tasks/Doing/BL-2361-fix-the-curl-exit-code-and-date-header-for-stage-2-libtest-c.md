---
id: BL-2361
title: Fix the exit code, stdout and Date header of stage 2 libtest cases 587, 1539, 696, 1543 and 1946
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-03
completed:
---
# BL-2361 — Fix the exit code, stdout and Date header of stage 2 libtest cases 587, 1539, 696, 1543 and 1946

## Goal

Each listed stage 2 libtest case that fails `errorcode` or `stdout` for a named reason is fixed so it passes on `linux-x64`.

## Context

Found by BL-2339 in CI run 47197043457 (https://github.com/StewartScottRogers/Surl/actions/runs/47197043457, commit 87e7024b), job "Upstream test cases (ubuntu-latest)", artifact `upstream-test-case-results-linux-x64` (`upstream-test-case-failures.linux-x64.txt`; download with `gh run download 47197043457`).

- 587 (errorcode): curl exited 52 (empty reply), expected 42 (aborted by callback).
- 1539 (errorcode): curl exited 0, expected 25 (upload failed).
- 696 (stdout): line 8 expected `HTTP/1.1 200 OK swsclose`, got no line.
- 1543 (stdout): line 1 expected `result 0`, got no line.
- 1946 (stdout): expected `Date == Thu, 01 Nov 2001 14:49:00 GMT`, got `Thu, 09 Nov 2010 14:49:00 GMT`; the HTTP server wrote its default Date instead of the one the case's reply carries (look in `Surl.Protocol.Http.UnitLibrary`).

BL-2359 may explain 696 and 1543 (empty stdout).

## Acceptance criteria

- [ ] Each case has its cause stated in the Notes.
- [ ] The defects are fixed with fast tests, and a Linux CI run shows the cases passing; the passing list and `Upstream-Test-Case-Pass-Rate.md` are updated from it.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
