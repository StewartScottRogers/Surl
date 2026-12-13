---
id: BL-2912
title: Stop test798's request landing in test673's recording in the upstream test-case run
priority: High
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-12
completed: 2026-12-12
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

- [x] The cause is found and stated in this task's Notes, with the code path.
- [x] Two cases running at once cannot share a port or a recording. A test proves it, for example a fake that hands two cases the same port in turn.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Cause: the runner is not in the library but in the test project (`UpstreamTestCasesAgainstSurlTests.CaseRun.RunSelectedCaseOnceAsync` -> `UpstreamTestCaseServerHalves.StartAsync`). Cases run side by side (`Parallel.ForEachAsync`), and each case binds its listeners on port 0, so the operating system numbers each listener on its own. `StartAsync` already redraws when two listeners of one case share a number across hosts (BL-1414), but nothing compared different cases: case A's IPv4 HTTP listener (`%HTTPPORT`) could draw the number case B's `::1` HTTP listener held. test798 uses `http://localhost:%HTTPPORT/...`, `localhost` resolves to `::1` first, so its curl reached test673's `::1` server half: test673 recorded `GET /we/want/798` and test798's own half recorded nothing.

Fix: `UpstreamTestCasePortRegistry` (one per run) holds every nonzero port of every live case; `StartAsync` redraws until its ports are free of other cases (as well as free of cross-host collisions) and `DisposeAsync` releases them. Tests: `UpstreamTestCasePortRegistryTests` and `UpstreamTestCaseServerHalvesPortTests` (a registry fake refusing the first draws proves the redraw; two live halves share no port, IPv4 against IPv6 included). Library production code is unchanged, so its coverage is unchanged; the whole-run upstream test passes locally on Windows.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Each upstream test case now holds its ports in a run-wide registry, so no two cases share a port number across hosts
