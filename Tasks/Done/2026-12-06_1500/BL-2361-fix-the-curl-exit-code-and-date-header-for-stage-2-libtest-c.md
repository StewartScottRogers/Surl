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
completed: 2026-12-03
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

- [x] Each case has its cause stated in the Notes.
- [x] The defects are fixed with fast tests, and a Linux CI run shows the cases passing; the passing list and `Upstream-Test-Case-Pass-Rate.md` are updated from it.

## Notes

All five cases pass on linux-x64 in CI run 47207808993 (commit dc1815eb): test587, test1539, test696, test1543 and test1946 are all `pass` in its results and are in upstream-test-cases-passing.linux-x64.txt (BL-2359, ad5367b2b). Causes: 696 and 1543 recorded an empty stdout because a `<tool>` case's `<data>` was compared with an --output file instead of standard output (`ChecksReplyDataAgainstStandardOutput`, BL-2359). 587, 1539 and 1946 depended on the per-case `CURL_TESTNUM` the libtests read to pick their reply (BL-2360): without it the lib program asked for the wrong test's data, so the exit code and the Date header of another case came back. No Surl server defect was found, so no server change was needed. The macOS list and pass-rate row were also updated from the same run (1,335 passed, 614 failing, BL-2363).

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. All five cases pass on linux-x64 since run 47207808993 (BL-2359 and BL-2360 runner fixes); macOS list updated
