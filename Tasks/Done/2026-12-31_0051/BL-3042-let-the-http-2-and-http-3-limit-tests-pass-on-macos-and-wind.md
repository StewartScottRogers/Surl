---
id: BL-3042
title: Let the HTTP/2 and HTTP/3 limit tests pass on macOS and Windows Arm
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp2LimitsTests.cs, Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp3LimitsTests.cs, Documentation/Planning/Decisions/ADR-0081-how-surl-serves-http-2.md]
requirement: FR-054
created: 2026-12-26
completed: 2026-12-26
---
# BL-3042 — Let the HTTP/2 and HTTP/3 limit tests pass on macOS and Windows Arm

## Goal

The tests BL-3032 and BL-3033 added pass, or skip, on every platform CI runs them on.

## Context

Pull request 271 ran them off Windows x64 for the first time. Two failed, neither for a Surl defect:

- `Get_ConnectionIdlePastIdleTimeoutBetweenTransfers_OpensANewConnectionAndExitsZero` on `macos-latest` (CI run 52053307155):
  curl exits 0 with both files over two connections, but writes `Connection 0 seems to be dead` and never reads the `GOAWAY`.
- `Download_SurlStoppedPartWay_IsCutOffAfterTheShutdownGrace` on `win-arm64` (release dry run 52053307191): the HTTP/3 build is
  not pinned there, but the test waited for a request before it noticed, so it failed where it should be inconclusive.

## Acceptance criteria

- [x] Each platform's answer to the idle connection has its own test, and both assert that surl ended the connection.
- [x] The stop test is inconclusive at once where no HTTP/3 build is pinned.
- [x] CI passes on Windows, Linux and macOS, and the release dry run's `win-arm64` conformance job passes.

## Notes

- 2026-12-26: On Windows x64, 20 passed and 1 skipped (the macOS test) in the two classes; build and format clean.
- That curl reads no `GOAWAY` on macOS because the system reports the closed connection first is inferred from its log, not proved.
- 2026-12-26: Pull request 272 (`dcda5f3ee`, merged as `5b9a20edc`): CI run 52057645933 passed on Windows, Linux and macOS. Release dry run 52057645913 passed; its `win-arm64` conformance job skipped the stop test in 5 ms.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Done. CI and the release dry run passed on pull request 272
