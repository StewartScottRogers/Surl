---
id: BL-2359
title: Find why 64 stage 2 libtest cases record an empty stdout on Linux CI
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2359 — Find why 64 stage 2 libtest cases record an empty stdout on Linux CI

## Goal

The 64 stage 2 libtest cases that fail `data` with "got no line" compare the libtest program's stdout with the expected reply, and the cause of the empty stdout is found and fixed.

## Context

Found by BL-2339 in CI run 47197043457 (https://github.com/StewartScottRogers/Surl/actions/runs/47197043457, commit 87e7024b), job "Upstream test cases (ubuntu-latest)", artifact `upstream-test-case-results-linux-x64` (`upstream-test-case-failures.linux-x64.txt`; download with `gh run download 47197043457`).

Cases: 500, 508, 510, 512, 514, 515, 516, 519, 528, 535, 544, 553, 554, 559, 560, 566, 573, 578, 580, 581, 585, 589, 598, 599, 645, 651, 653, 654, 655, 666, 667, 668, 670, 671, 672, 673, 676, 1485, 1500, 1502, 1503, 1504, 1505, 1511, 1515, 1517, 1540, 1541, 1549, 1551, 1554, 1567, 1573, 1576, 1577, 1579, 1948, 2023, 3025, 3033, 3101, 3103, 3104, 3207.

Every one reports `fail data: line 1 differs: expected "<first stdout line>", got no line` with curl exit 0. In case 500 the libtest's own debug trace shows the 200 reply, its headers and the body `-foo-` arrived and `Test ended with result 0`, and the server half logs an exchange with no failure, so the exchange succeeded and only the captured stdout is empty. Stage 1 cases (2402, 2404, 2407, 2502) pass through the same client, so look at what differs: how these libtests write the received data (stdout versus a callback or file) and how the runner captures it (`UpstreamLibtestTestCaseClient`, `UpstreamCurlRunner` in `Conformance/Surl.Conformance.UnitLibrary`). Upstream curl is the oracle; measure with `Record-CurlExchange.ps1` where it helps, never the Curl port.

## Acceptance criteria

- [x] The cause of the empty stdout is stated in the Notes, with the evidence.
- [x] A fast test pins the fix, and a Linux CI run (`dispatch-workflow.ps1`) shows the listed cases passing or failing for a different, recorded reason.
- [x] Cases that still fail have their own Backlog task, and `upstream-test-cases-passing.linux-x64.txt` gains the ones that now pass.

## Notes

Cause: for a `<tool>` case `UpstreamTestCaseCommandLine` passes no `--output`, so `curl<N>.out` was never written; the verify checker compared `<reply><data>` with that missing file (empty), hence 'got no line' while the exchange succeeded. Stage 1 cases pass because they carry no `<data>`. A libtest's body goes to its stdout. Fix: `ChecksReplyDataAgainstStandardOutput` (3 fast tests); the run reads the client's stdout when the file is absent and the case names a tool. Evidence: CI run 47197043457 case 500 trace (200 reply and -foo- body received, result 0). Confirmation run: 47207808993 (https://github.com/StewartScottRogers/Surl/actions/runs/47207808993, commit dc1815eb, Linux job succeeded): all 64 listed cases pass; linux-x64 is 1,503 passed, 2 failed (614 data, predating BL-2363; 1533 timeout, BL-2362), 508 skipped, 99.9%. 89 cases newly pass and are added to upstream-test-cases-passing.linux-x64.txt (no line removed); Upstream-Test-Case-Pass-Rate.md updated. No case of this task still fails, so no follow-up task is needed.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Blocked. Waiting for run:47205801838 (ci.yml)
- 2026-12-03: Blocked -> Backlog. CI run 47205801838 completed; verdicts ready to read
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session); run 47205801838's ubuntu upstream-test-case job succeeded
- 2026-12-03: Doing -> Blocked. Waiting for run:47207808993 (ci)
- 2026-12-03: Blocked -> Backlog. CI run 47207808993 completed; Linux upstream-test-case job succeeded, verdicts ready to read
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Cause found and fixed (ChecksReplyDataAgainstStandardOutput); CI run 47207808993: all 64 cases pass on linux-x64, passing list and pass rate updated
