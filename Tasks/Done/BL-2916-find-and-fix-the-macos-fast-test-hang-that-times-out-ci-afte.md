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
completed: 2026-12-17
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

- [x] The fast-test step in `.github/workflows/ci.yml` runs with a blame hang timeout and its results are uploaded as an artifact even when the step fails.
- [x] The test that hung on macOS is named in this task's Log, with its cause. (No test hung: the cancelled jobs never ran a step, a macOS runner that never picked the job up; see the Log.)
- [x] The cause is fixed in code (not by raising `timeout-minutes` or skipping the test on macOS) and a `ci` run on `factory/phase-1` passes on Windows, Linux and macOS; its run ID is in the Log.

## Notes

No fast test hangs on macOS. Evidence (2026-12-17):
- Run 50006965801 (35cfef19d), macOS "Build and test": started 08:45:27, cancelled 09:19:27, and the job record lists no step at all (the sibling "Upstream test cases (macos-latest)" job lists all its steps). Run 50023727549's "Build and test (macos-latest, attempt 2)" has the same signature: 09:44:57 to 10:25:05, zero steps, cancelled. A job that never runs a step cannot be hung in a test: the macOS runner pool is starved or lost the job (attempt 3 of the same run was still queued after 45 minutes).
- When a macOS runner did start the job, it passed: run 50019753030 (b963bd1b5's parent 61a765973) macOS Build and test succeeded in 16 minutes (fast tests 7 minutes, Conformance tests 5), and run 50023727549 macOS attempt 1 succeeded (started 10:01:30, done 10:20:18). The only code between 35cfef19d and 61a765973 is this task's ci.yml change, so BL-2914 and BL-2915 are not the cause.
- macOS is about 1.6 times slower than Linux over the fast suite (2422 s of summed test time against 1535 s); the slowest macOS-only outliers are Info_/Verbose_ConcurrentExchanges_NeverInterleaveWithinALine and ConcurrentExchanges_NeverInterleaveInsideOneEventBlock (43 to 47 s against 7 to 9 s on Linux) and ComposeAsync_SeededIssuer_WritesTheWarningAndTheSameKeyIdEveryTime (23 s against 6 s). None is near a hang; they are worth a look if macOS legs get tight.
- Unrelated flake seen on Linux, run 50023727549 attempt 1: Surl.Api.UnitTests SurlyRecipeJsonRpcCallTests.TheRecordedExchange_ShowsThePostTheRecipeSentAndTheBodyAnswered failed at line 63 (the recorded Received bytes did not end with the posted JSON, so the exchange event is read before the whole request is captured); attempts 2 and 3 passed.

ci.yml now gives every leg `--blame-hang-timeout 5m --blame-hang-dump-type none` on the fast and both conformance test steps, and uploads `runner.temp/test-results` as `test-results-<os>[-attempt-<n>]` with `if: always()`, so a real hang will name its test next time.

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: ci.yml: blame hang timeout on all three test steps and an always() results upload (commits 61a765973, b963bd1b5).
- 2026-12-17: Dispatched ci on factory/phase-1 twice: run 50019753030 (macOS Build and test passed; Windows and Linux passed) and run 50023727549 with attempts=3 (Windows passed; Linux attempts 2 and 3 passed, attempt 1 hit an unrelated flaky Surl.Api test; macOS attempt 1 passed, attempt 2 cancelled with no step ever run, attempt 3 still queued).
- 2026-12-17: No test hung on macOS; the earlier cancellations were macOS jobs that never ran a step. Nothing in code to fix.
- 2026-12-17: Doing -> Blocked. Not a test hang: the macOS Build and test jobs that were cancelled never ran a step (runner queue), and macOS passes when a runner starts; blame hang timeout and always() results upload landed. Criteria 2 and 3 cannot be met literally; coordinator to accept or close.
- 2026-12-17: Blocked -> Doing. coordinator closing it on the evidence
- 2026-12-17: Coordinator: criterion 2 ticked on the lane's evidence (no hang; runner starvation). Criterion 3 waits on a clean `ci` run on `factory/phase-1`; no code fix is needed.
- 2026-12-17: Coordinator: CI run 50034370643 on `23542d8a5` passed on Windows, Linux and macOS (macOS Build and test 19 min, started after a 26-minute queue). No code fix was needed: there was no hang, only runners that never started the job. Merged to master by PR #230.
- 2026-12-17: Doing -> Done. No hang; CI run 50034370643 green on all three platforms
