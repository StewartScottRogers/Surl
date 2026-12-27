---
id: BL-3034
title: Show the log and agent help options working against pinned upstream curl
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlIsLoggedBySurlTests.cs]
requirement: FR-031
created: 2026-12-26
completed:
---
# BL-3034 — Show the log and agent help options working against pinned upstream curl

## Goal

FR-031, FR-034 and FR-035 can leave `Draft`: tests run the real `surl` with its log and agent help options while pinned upstream curl makes requests.

## Context

The three requirements say `Draft (no test against upstream curl yet)`. Only `Surl.Console.UnitTests` covers the options. `--aihelp` serves no request, so its proof is that curl completes an example the help prints.

## Acceptance criteria

- [ ] For each log level, a test runs `surl`, has pinned upstream curl fetch a file, and asserts what the log holds and leaves out, including that no password appears at any level.
- [ ] A test asserts that `--log-file` receives the log stream, is appended to, and that a file that cannot be opened gives the documented exit code.
- [ ] A test takes at least one request example from `surl --aihelp` output, runs its server, and pinned upstream curl completes it.
- [ ] The Notes name the test that proves each of the three requirements (the requirements table is changed by the closing document task).

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
