---
id: BL-2912
title: Stop test798's request landing in test673's recording in the upstream test-case run
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary]
requirement: none
created: 2026-12-12
completed:
---
# BL-2912 — Stop test798's request landing in test673's recording in the upstream test-case run

## Goal

Each upstream test case's composed server half records only its own case's requests, so `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase` never fails because one case's request lands in another's recording.

## Context

CI run 49062221064 (commit `90faa370a`, 2026-12-12), job "Upstream test cases (ubuntu-latest)", failed `Surl.Conformance.UpstreamTestCases.UnitTests`' `RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase` with 1503 passing and 2 failing:
- `test673: fail protocol: line 10 differs: expected "AB\r\n", got "AGET /we/want/798 HTTP/1.1\r\n"`
- `test798: fail protocol: the server half recorded nothing`

test798's request reached test673's server half. macOS and the earlier runs on Linux passed. The likely cause is cases running side by side, where one case's curl reaches a port another case's server half now holds: a port freed and reused, a port chosen before it is bound, or a recording shared by listen address. Start from how the runner picks ports and attaches recordings to cases in `Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary`.

## Acceptance criteria

- [ ] The cause is found and stated in this task's Notes, with the code path.
- [ ] Two cases running at once cannot share a port or a recording. A test proves it, for example a fake that hands two cases the same port in turn.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
