---
id: BL-3008
title: Let the conformance port tests accept a second draw of numbers
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3008 — Let the conformance port tests accept a second draw of numbers

## Goal

`UpstreamTestCaseServerHalvesPortTests` passes when another program on the machine holds one of the numbers its registry draws.

## Context

`StartAsync_ListensOnlyOnTheNumbersTheRegistryGaveBeforeAnythingWasBound` failed once on Ubuntu, in CI run 51598643233 on `master` at `4bcca79c7`, with `Sequence contains more than one element`: its registry had been asked twice. `UpstreamTestCaseServerHalves.StartAsync` draws again, up to 20 times, when a number is in use, so that is right behaviour and the test is wrong to allow one draw only. Which program held the number is not known. It can stop the required checks and the release run of BL-3007, so it goes first.

## Acceptance criteria

- [x] The failure is reproduced on purpose by a test that failed before the fix.
- [x] No test in `UpstreamTestCaseServerHalvesPortTests` depends on how many draws were needed.
- [x] The tests still fail when a listener binds a number the registry did not give.

## Notes

- Reproduced: with the first drawn number in use, the test failed with the CI run's own error. It is now a data row of that test.
- Likely cause of the extra draws, not proved: the tests of this class run side by side, each with its own registry over the same 10,000 numbers. `StartAsync_ANumberTheRegistryGaveIsInUse_DrawsAgain` needed a third draw by itself in 1 of 9 local runs.
- With the TFTP listener put on port 0 for a moment, both rows of the listening test failed, so a number the registry did not give is still caught.
- Fast suite: 106 projects, 40,603 passed, 0 failed, 12 skipped; the class passed 20 of 20 repeats.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. The port tests accept any number of draws, and still catch a listener on a wrong number
