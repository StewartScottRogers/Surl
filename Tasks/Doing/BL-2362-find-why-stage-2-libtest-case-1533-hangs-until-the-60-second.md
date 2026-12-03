---
id: BL-2362
title: Find why stage 2 libtest case 1533 hangs until the 60 second stop on Linux CI
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance]
requirement: none
created: 2026-12-03
completed:
---
# BL-2362 — Find why stage 2 libtest case 1533 hangs until the 60 second stop on Linux CI

## Goal

Case 1533 (`KEEP_SENDING_ON_ERROR` over a 401 reply) completes instead of stopping at the runner's 60 second limit, or its cause is recorded.

## Context

Found by BL-2339 in CI run 47197043457 (https://github.com/StewartScottRogers/Surl/actions/runs/47197043457, commit 87e7024b), artifact `upstream-test-case-results-linux-x64`, file `upstream-test-case-timeout-output.linux-x64.txt`.

The libtest prints the 401 and `HTTP error before end of send, stop sending` twice with the expected connection counts (1 and 1); stdout is 0 bytes and curl was stopped at 60 s. The request that sets `CURLOPT_KEEP_SENDING_ON_ERROR` is where it stalls: check whether the HTTP server half keeps reading the upload and answers or closes early (`Surl.Protocol.Http.UnitLibrary`, `Surl.HttpServing.UnitLibrary`), and whether the case's reply handling is replayed correctly.

## Acceptance criteria

- [ ] The cause is stated in the Notes with evidence from the timeout output.
- [ ] The defect is fixed with a fast test, and a Linux CI run shows 1533 passing or failing for a different, recorded reason.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
