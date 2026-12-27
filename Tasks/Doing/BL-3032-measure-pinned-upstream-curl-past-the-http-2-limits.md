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
completed:
---
# BL-3032 — Measure pinned upstream curl past the HTTP/2 limits

## Goal

Tests show what pinned upstream curl does when it meets each HTTP/2 limit of ADR-0081 decision 7 that a real curl can reach.

## Context

ADR-0081's Consequences ask for the `413`, `FRAME_SIZE_ERROR`, `FLOW_CONTROL_ERROR` and idle `GOAWAY` cases; BL-371 left them unmeasured. No test class names them (checked 2026-12-26). Curl keeps to the frame size and window it is given, so two of the four may be out of its reach: show that rather than assume it. `UpstreamCurlFetchesFromSurlOverHttp2Tests` shows how to run the pinned build.

## Acceptance criteria

- [ ] `UpstreamCurlMeetsSurlHttp2LimitsTests` runs pinned upstream curl against `surl` for an upload past `--max-filesize` (declared length and undeclared) and an idle connection past `--idle-timeout`, asserting exit code, status and that no partial upload is left.
- [ ] For `FRAME_SIZE_ERROR` and `FLOW_CONTROL_ERROR`, either a test as above, or an ADR-0081 amendment that says why curl cannot cause it and names the unit test that proves Surl's answer.
- [ ] An ADR-0081 amendment records the measured exit codes and corrects the Consequences.
- [ ] A Surl defect found is fixed when small, otherwise filed as its own task.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
