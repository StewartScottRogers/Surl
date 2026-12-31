---
id: BL-3062
title: Let the port tests of the upstream test-case servers survive a port another program holds
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: NFR-002
created: 2026-12-27
completed: 2026-12-27
---
# BL-3062 — Let the port tests of the upstream test-case servers survive a port another program holds

## Goal

No test of `Surl.Conformance.UpstreamTestCases.UnitTests` fails because another program holds a port the test drew.

## Context

- Trial release run 52168737728 (pull request 276), job `Fast tests linux-arm64 (all)`: `UpstreamTestCaseServerHalvesPortTests.StartAsync_AListenerCannotBind_TheErrorNamesItsSchemeTransportAndAddress` expected the Unix socket listener to be the one that cannot bind, but "The http listener over TCP on 127.0.0.1:23735 could not bind: AddressInUse" came first. The registry gives ports of its own range; it cannot know that another process holds one.
- BL-3008 let two sibling tests accept a second draw of numbers. This one, and perhaps others, does not. The registry's tests may run beside each other and beside other test projects.

## Acceptance criteria

- [x] The test proves that the error names the scheme, the transport and the address of the Unix socket listener, also when a drawn TCP port is held by another program. A test that holds a drawn port on purpose shows it.
- [x] Every other test in the project that binds a drawn port was checked for the same fault; the Notes name each and what was found.
- [x] Only "address in use" on a drawn port leads to another draw, a bounded number of times; any other failure fails the test at once.

## Notes

- Cause: `UpstreamTestCaseServerHalves.StartAsync` drew again on every failure, so the test's Unix socket failure used all 20 draws, and a TCP port held during the twentieth was the failure reported.
- Fix: the two helpers (`UpstreamTestCaseServerHalves.StartAsync`, `UpstreamTestCaseTlsSrpServerHalf.Start`) draw again only for a drawn port in use (`UpstreamTestCaseDrawnPortFailure`).
- Windows reports "access denied", not "address in use", when the other program holds the port exclusively on the wildcard address (measured on Windows 11). On Windows that counts as in use; elsewhere it does not.
- Reproduced before the change: the new data rows 0, 1 and 20 all failed; row 20 failed with the CI run's own message.
- Other tests binding a drawn port:
  - `UpstreamTestCaseServerHalvesPortTests`: `ListensOnlyOnTheNumbers...`, `ANumberTheRegistryGaveIsInUse_DrawsAgain`, `TwoCasesAtOnce_ShareNoPort`, `DisposeAsync_ReleasesThePortsTheCaseHeld` - no fault: they succeed on whichever draw is last (BL-3008).
  - `UpstreamTestCaseTlsSrpServerHalfTests.Start_ANumberTheRegistryGaveIsInUse_DrawsAgain...` - same kind of fault: it required exactly two draws. Fixed.
  - Same class: `DisposeAsync_CalledTwice`, `DisposeAsync_AfterAConnectionWasAccepted`, `DisposeAsync_ReleasesThePortsTheHalfHeld` - no fault. `Start_EveryDrawIsInUse_GivesUpAfterTheMostDraws` - no fault: every draw holds the occupant first, so exactly 20 draws.
  - `UpstreamTestCasesAgainstSurlTests` (Integration) - binds through the two helpers, so it redraws as they do.
- The tests that hold a port use one the system gave them (port 0), outside the registry's 20000-29999, so no other test can draw it.

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. The port tests of the upstream test-case servers draw other numbers only when a drawn one is in use, and name the Unix socket listener even then
