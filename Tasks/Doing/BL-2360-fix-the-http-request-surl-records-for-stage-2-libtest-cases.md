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
completed:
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

- [ ] Each case, or group sharing a cause, has its cause stated in the Notes.
- [ ] The defects are fixed with fast tests, and a Linux CI run shows the cases passing; `upstream-test-cases-passing.linux-x64.txt` and `Upstream-Test-Case-Pass-Rate.md` are updated from it.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
