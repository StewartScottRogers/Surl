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
completed:
---
# BL-3008 — Let the conformance port tests accept a second draw of numbers

## Goal

`UpstreamTestCaseServerHalvesPortTests` passes when another program on the machine holds one of the numbers its registry draws.

## Context

`StartAsync_ListensOnlyOnTheNumbersTheRegistryGaveBeforeAnythingWasBound` failed once on Ubuntu, in CI run 51598643233 on `master` at `4bcca79c7`, with `Sequence contains more than one element`: its registry had been asked twice. `UpstreamTestCaseServerHalves.StartAsync` draws again, up to 20 times, when a number is in use, so that is right behaviour and the test is wrong to allow one draw only. Which program held the number is not known. It can stop the required checks and the release run of BL-3007, so it goes first.

## Acceptance criteria

- [ ] The failure is reproduced on purpose by a test that failed before the fix.
- [ ] No test in `UpstreamTestCaseServerHalvesPortTests` depends on how many draws were needed.
- [ ] The tests still fail when a listener binds a number the registry did not give.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
