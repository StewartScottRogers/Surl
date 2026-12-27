---
id: BL-3032
title: Measure pinned upstream curl past the HTTP/2 limits
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp2LimitsTests.cs, Documentation/Planning/Decisions/ADR-0081-how-surl-serves-http-2.md]
requirement: FR-054
created: 2026-12-26
completed: 2026-12-26
---
# BL-3032 — Measure pinned upstream curl past the HTTP/2 limits

## Goal

Tests show what pinned upstream curl does when it meets each HTTP/2 limit of ADR-0081 decision 7 that a real curl can reach.

## Context

ADR-0081's Consequences ask for the `413`, `FRAME_SIZE_ERROR`, `FLOW_CONTROL_ERROR` and idle `GOAWAY` cases; BL-371 left them unmeasured. No test class names them (checked 2026-12-26). Curl keeps to the frame size and window it is given, so two of the four may be out of its reach: show that rather than assume it. `UpstreamCurlFetchesFromSurlOverHttp2Tests` shows how to run the pinned build.

## Acceptance criteria

- [x] `UpstreamCurlMeetsSurlHttp2LimitsTests` runs pinned upstream curl against `surl` for an upload past `--max-filesize` (declared length and undeclared) and an idle connection past `--idle-timeout`, asserting exit code, status and that no partial upload is left.
- [x] For `FRAME_SIZE_ERROR` and `FLOW_CONTROL_ERROR`, either a test as above, or an ADR-0081 amendment that says why curl cannot cause it and names the unit test that proves Surl's answer.
- [x] An ADR-0081 amendment records the measured exit codes and corrects the Consequences.
- [x] A Surl defect found is fixed when small, otherwise filed as its own task.

## Notes

- `UpstreamCurlMeetsSurlHttp2LimitsTests`: 413 exit 0 (22 with `-f`), declared and undeclared; stalled upload exit 16; idle between transfers exit 0 on a new connection. No Surl defect found, no production change.
- FRAME_SIZE_ERROR and FLOW_CONTROL_ERROR are out of curl's reach: ADR-0081 Amendment 1 names the unit tests.
- `--limit-rate` cannot make the stall reliably, so a relay inside the test file does.
- Run on Windows only; CI runs Linux and macOS.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Measured pinned curl at the limits; tests and ADR-0081 Amendment 1 written.
- 2026-12-26: Doing -> Done. Tests show pinned upstream curl at the HTTP/2 limits; ADR-0081 Amendment 1 records the exit codes
