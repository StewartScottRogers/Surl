---
id: BL-2916
title: Find and fix the macOS fast-test hang that times out CI after the BL-2914 and BL-2915 merges
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/ci.yml]
requirement: none
created: 2026-12-17
completed:
---
# BL-2916 — Find and fix the macOS fast-test hang that times out CI after the BL-2914 and BL-2915 merges

## Goal

The `CI` workflow's "Build and test (macos-latest)" job finishes inside its 30-minute limit again on `factory/phase-1`, so the shift can merge to `master`.

## Context

CI run 50006965801 on `35cfef19d` (2026-12-17): every job passed except "Build and test (macos-latest)", which was cancelled at its 30-minute `timeout-minutes` on both attempt 1 and attempt 2 (re-run of the failed job). Windows took 9 minutes and Linux 11. The last green run, 49067250539 on `b07fc2665`, took 7 minutes on macOS. GitHub keeps no log for a cancelled job (the job-log API answers BlobNotFound), and the test step writes trx only into `runner.temp`, so which test hangs is unknown.

Commits between the green and the red head that touch fast tests:
- BL-2914 (`3f0a83602`): `masque://` also served over HTTP/1.1 Upgrade on TCP (`MasqueUpgradeProtocolServer`); TCP+UDP on one port; counts shifted in `ExtendedProtocolServersTests`, `MasqueTunnelCompositionTests`, `SurlServerTests.Masque`, `CommandLineRunnerExtendedProtocolTests`.
- BL-2915 (`d7b425619`): `SurlServer.StopServingAsync` now disposes the serving before ending the recording; new `SurlServerTests.WireGuard` test `StopAsync_WireGuardSessionConfirmed_RecordsTheSessionEndedWithItsPacketCounts`.
- BL-2908 / BL-2737 / BL-2793 / BL-2798 changed only `Integration` tests and `CurlPortBuilds.json`.

Lanes run on Windows only, so find the hang from CI:
1. Make the fast-test step report a hang: add `--blame-hang-timeout 5m --blame-hang-dump-type none` (the Sequence file names the test that was running), and upload `runner.temp/test-results` with `if: always()` (a cancelled job still runs `always()` steps for a short grace period, and a hang caught by the blame timeout ends the step itself before the 30-minute limit). Keep it for every leg; it is cheap.
2. Dispatch `ci` once on `factory/phase-1` with `.claude\skills\task-board\dispatch-workflow.ps1 -Id BL-2916 -Workflow ci -Ref factory/phase-1` and park in `Blocked` with "Waiting for run:<id>" if you cannot wait in the foreground.
3. Read the artifact's Sequence/trx, fix the hanging test or the production code behind it (a real defect on macOS, not a longer timeout), and prove it with a second dispatch.

## Acceptance criteria

- [ ] The fast-test step in `.github/workflows/ci.yml` runs with a blame hang timeout and its results are uploaded as an artifact even when the step fails.
- [ ] The test that hung on macOS is named in this task's Log, with its cause.
- [ ] The cause is fixed in code (not by raising `timeout-minutes` or skipping the test on macOS) and a `ci` run on `factory/phase-1` passes on Windows, Linux and macOS; its run ID is in the Log.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
