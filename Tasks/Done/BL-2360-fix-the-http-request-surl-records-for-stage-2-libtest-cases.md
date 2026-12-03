---
id: BL-2360
title: Fix the request the Linux libtest run records for stage 2 cases 545, 556, 584, 643 and 1571 to 1581
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2360 — Fix the request the Linux libtest run records for stage 2 cases 545, 556, 584, 643 and 1571 to 1581

## Goal

Each listed stage 2 libtest case fails `protocol` for a named reason, and the Surl or runner defect behind it is fixed so the case passes on `linux-x64`.

## Context

Found by BL-2339 in CI run 47197043457 (https://github.com/StewartScottRogers/Surl/actions/runs/47197043457, commit 87e7024b), job "Upstream test cases (ubuntu-latest)", artifact `upstream-test-case-results-linux-x64` (`upstream-test-case-failures.linux-x64.txt`; download with `gh run download 47197043457`).

Failure lines (verify `protocol`, the request the libtest sent):
- 545: line 4 expected `Content-Length: 46`, got `Content-Length: 4`.
- 584: line 4 expected `Content-Length: 156`, got `Content-Length: 0`.
- 643: line 4 expected `Content-Length: 676`, got `Transfer-Encoding: chunked`.
- 556: expected `GET /556`, got `GET /0` (the test number reaches the libtest as 0).
- 1571, 1572, 1575, 1581: line 4 expected `Content-Length: 3`, got an empty line.
- 1574: expected `GET /15740001`, got `IGLOO /15740001`.
- 1578, 1580: expected `PUT /15780001` style requests, got `CURL /15780001`.

The libtest builds its request from its program arguments and the test number; check how the runner passes both (`UpstreamLibtestTestCaseClient`, `UpstreamTestCaseLibtests` in `Conformance/Surl.Conformance.UnitLibrary`) before looking at Surl's HTTP server. Group by shared cause where it is one defect; BL-2359 may explain some.

## Acceptance criteria

- [x] Each case, or group sharing a cause, has its cause stated in the Notes.
- [x] The defects are fixed with fast tests, and a Linux CI run shows the cases passing; `upstream-test-cases-passing.linux-x64.txt` and `Upstream-Test-Case-Pass-Rate.md` are updated from it.

## Notes

Cause (one, shared by every listed case): runtests puts the case's number in the environment variable CURL_TESTNUM, and a libtest reads it as its test number; the runner set none, so the libtest ran as test 0. 556 sent GET /0; 545 (lib544), 584, 643 chose the wrong body; 1571 to 1581 (lib1571, lib1576 shared by several cases) chose custom method and body by test number (IGLOO, CURL, no Content-Length). Fix: UpstreamTestCaseCommandLine.Build sets CURL_TESTNUM for every <tool> case (a case's own <setenv> wins). Only Linux CI can confirm (libtests is built for linux-x64 only); the passing list and pass-rate file are updated from that run. Confirmed by CI run 47207808993 (commit dc1815eb): 545, 556, 584, 643 and 1571 to 1581 all pass on linux-x64 and are in the passing list (1,503 passed, 99.9%; recorded under BL-2359's commit). No case still fails, so no follow-up task is needed.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. Blocked on a Linux CI run of the fix (commit 750001f0c, on factory/phase-1).
- 2026-12-03: Run 47207393538 was cancelled (dispatched before the push settled); waiting for run:refused: (ci.yml) on 5c3f71c53.
- 2026-12-03: Waiting for run:47207808993 (ci), dispatched under BL-2359 on factory/phase-1 with this fix (750001f0c) and BL-2359's (f873764bd).
- 2026-12-03: Blocked -> Backlog. CI run 47207808993 completed; Linux upstream-test-case job succeeded, verdicts ready to read
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. CURL_TESTNUM fix confirmed by CI run 47207808993: 545, 556, 584, 643 and 1571-1581 pass on linux-x64
