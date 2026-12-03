---
id: BL-2343
title: Record the newly played precheck and postcheck cases in the win-x64 passing list
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2341, BL-2342, BL-2332]
touches: [Documentation/Conformance]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2343 — Record the newly played precheck and postcheck cases in the win-x64 passing list

## Goal

A full Windows run of the upstream cases with BL-2341 and BL-2342 in place has given the 22 cases (8, 241, 608, 610-615, 624, 625, 627, 638, 639, 762, 1082, 1083, 1443, 1444, 1446, 1583, 1683) a verdict; the passing ones are in `Documentation/Conformance/upstream-test-cases-passing.win-x64.txt`, the pass-rate file says so, and each failure has a task.

## Context

Run `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory=Integration&TestCategory=UpstreamTestCases"`
on Windows with the pinned reference curl 8.21.0 (`C:\Program Files\Git\mingw64\bin\curl.exe`,
SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`). The run writes
`upstream-test-case-results.win-x64.txt`, the failures file and its own passing list beside the
test assembly (`UpstreamTestCasesAgainstSurlTests.CompareWithThePassingListAsync` also logs the
lines to add). 241 and 1083 are `http-ipv6`; they pass only where `ip6-localhost` resolves. Linux
and macOS rows come from the next CI run; this task records Windows only and says so.

Stand-in: none; this is evidence.

## Acceptance criteria

- [x] The Notes give the run's date, commit, and each of the 22 cases' outcome (pass, fail with reason, or skip with reason).
- [x] `Documentation/Conformance/upstream-test-cases-passing.win-x64.txt` gains exactly the cases among the 22 that passed, and no line is removed.
- [x] `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md` has a paragraph recording the change with the counts, and its `win-x64` row and `precheck`/`postcheck` skip counts match the run.
- [x] Each failing case, or group with one cause, has a Backlog task naming the cases, the failure reason and the project to fix; their IDs are in the Notes.
- [x] The fast tests pass after the documentation change (`dotnet test --filter "TestCategory!=Integration"`).

## Notes

Run 2026-12-03, commit 1ffe549f (BL-2342's 9d054d4b8 included), win-x64, reference curl 8.21.0 pin verified. Result: 1,204 passed, 1 failed, 808 skipped.
- Pass: 8, 608, 610, 611, 612, 613, 615, 624, 625, 627, 638, 639, 762, 1082, 1443, 1444, 1446, 1583, 1683 (19).
- Fail: 614 data (SFTP SETSTAT answered OP_UNSUPPORTED, curl exit 21) -> BL-2363.
- Skip: 241 and 1083 precheck (ip6-localhost does not resolve here).
- Skip counts now: precheck 6, postcheck 6, no-server-half 88.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. win-x64 run recorded: 19 of 22 cases pass and are listed (1,204 passed), 614 failed (BL-2363), 241 and 1083 skip on ip6-localhost
