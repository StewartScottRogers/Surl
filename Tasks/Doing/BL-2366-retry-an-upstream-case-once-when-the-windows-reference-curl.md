---
id: BL-2366
title: Retry an upstream case once when the Windows reference curl fails with libssh2 -8 beside Surl
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed:
---
# BL-2366 — Retry an upstream case once when the Windows reference curl fails with libssh2 -8 beside Surl

## Goal

An upstream test case whose pinned Windows reference curl ends with exit 2 and
`Failure establishing ssh session: -8, Unable to exchange encryption keys` is run once more, so the
runner no longer reports ADR-0062's 1-in-256 libssh2 defect as a Surl defect.

## Context

BL-2351 found that the intermittent `errorcode` failures of SSH cases (1459 once; 639, 612 and 640
in later runs of `CurlPortBesideUpstreamCurlOverUpstreamTestCasesTests`) are ADR-0062: libssh2 1.11.1
on WinCNG hashes a K with a zero top byte wrongly. ADR-0062 decision 2 forbids working around it in
Surl; this task changes only the test runner (`UpstreamTestCasesAgainstSurlTests.CaseRun.RunCaseAsync`),
which may retry a case once, and only when curl's stderr names that message, on the Windows pin.

## Acceptance criteria

- [ ] A case whose first run ends with exit 2 and `-8, Unable to exchange encryption keys` on the Windows pin is run once more, with fresh server halves; any other failure is not retried.
- [ ] A unit test pins the retry condition (the exact stderr text and exit code).
- [ ] The retry is noted in the case's output so a run that needed it says so.

## Notes

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
