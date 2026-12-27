---
id: BL-3033
title: Measure pinned upstream curl past the HTTP/3 limits and with an Alt-Svc cache
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlMeetsSurlHttp3LimitsTests.cs, Documentation/Planning/Decisions/ADR-0082-how-surl-serves-http-3-over-quic.md]
requirement: FR-055
created: 2026-12-26
completed: 2026-12-26
---
# BL-3033 — Measure pinned upstream curl past the HTTP/3 limits and with an Alt-Svc cache

## Goal

Tests show what pinned upstream curl does past each HTTP/3 limit of ADR-0082 decision 7 it can reach, and that it moves to HTTP/3 from an `--alt-svc` cache Surl filled.

## Context

ADR-0082's Consequences ask for these; BL-385 left them unmeasured. BL-709 has since built `H3_VERSION_FALLBACK`. No test class runs curl with `--alt-svc` (checked 2026-12-26). Curl ignores `Alt-Svc` on some hosts and ports, so measure it before deciding what the test expects.

## Acceptance criteria

- [x] `UpstreamCurlMeetsSurlHttp3LimitsTests` runs pinned upstream curl for an upload past `--max-filesize` and an idle connection, and for each other decision 7 limit curl can reach, asserting exit code, status and that no partial upload is left.
- [x] A test runs curl twice with one `--alt-svc` file: the first answer comes over TCP and fills it, the second comes over HTTP/3; or an amendment records, with the measured output, why curl does not switch.
- [x] A test or an amendment states what curl does on `H3_VERSION_FALLBACK`.
- [x] An ADR-0082 amendment records the measurements and corrects the Consequences; a limit curl cannot reach names the unit test that proves it.

## Notes

- `UpstreamCurlMeetsSurlHttp3LimitsTests` (12 tests, green on Windows); measurements and the limits curl cannot reach are in ADR-0082 amendment 8. No Surl defect, no production change.
- The Linux and macOS behaviour is unproved until CI runs them; where surl closes or discards the connection, only "curl failed" is asserted there.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Measured pinned curl (static 8.21.0, Windows); tests and ADR-0082 amendment 8 written.
- 2026-12-26: Doing -> Done. Pinned upstream curl is measured past the HTTP/3 limits, on H3_VERSION_FALLBACK and with an Alt-Svc cache (ADR-0082 amendment 8)
