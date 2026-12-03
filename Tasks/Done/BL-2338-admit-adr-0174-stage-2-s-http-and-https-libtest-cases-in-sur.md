---
id: BL-2338
title: Admit ADR-0174 stage 2's http and https libtest cases in Surl.Conformance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitLibrary, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2338 — Admit ADR-0174 stage 2's http and https libtest cases in Surl.Conformance

## Goal

`UpstreamTestCaseLibtests.AdmittedNumbers` holds stage 1 plus every stage 2 case of ADR-0174 decision 5 (the libtest cases whose `<server>` is only `http` and/or `https`, about 230), and a fast test proves the list matches the imported data, so the Linux run plays them.

## Context

ADR-0174 (`Documentation/Planning/Decisions/ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md`)
decision 5: stage 1 (2402, 2404, 2407, 2502) is admitted and passes on `linux-x64` (BL-1325,
BL-1326; `Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md`). Stage 2 is "the `http` and
`https` libtest cases (about 230)". Today
`Conformance/Surl.Conformance.UnitLibrary/UpstreamTestCaseLibtests.cs` line 16 is
`AdmittedNumbers { get; } = new HashSet<int> { 2402, 2404, 2407, 2502 }`.

The pinned libtest entry in `UpstreamCurlBuilds.json` is the single multi-program binary
`libtests` (SHA-256 `040083EC...EF4D`), which holds every libtest program, so no new pin or download
is needed. Decision 6 still applies: a case with a `<precheck>`, `<postcheck>`, Perl command or
`%PERL` keeps its more specific skip reason; a case whose program the binary lacks is
`libtest-not-built:<name>`; Windows and macOS keep `libtest`.

Derive the set from `Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/test*`: `<tool>`
naming a `lib...` program, and the trimmed non-empty `<server>` lines all in {`http`, `https`}.
Write it as a literal sorted list in the source (decision 5: "a batch of case numbers"), with
the XML doc naming stage 2, and add a fast test that computes the set from the imported data with
the existing case parser and asserts equality, so the list cannot drift.

Stand-in: no effect on Surl's surface; this is conformance coverage.

## Acceptance criteria

- [x] `AdmittedNumbers` holds the four stage 1 numbers and the stage 2 numbers; its XML doc says stage 1 and 2 of ADR-0174 decision 5 and that stage 3 is not yet admitted.
- [x] A fast test (no `Integration` category) in `Surl.Conformance.UnitTests` derives the stage 2 set from the imported data and asserts `AdmittedNumbers` equals it plus stage 1; the Notes give the count.
- [x] Every fast test that pins how many cases skip `libtest` (pass-rate file and statement tests) is updated to the new count or shown unaffected, and `dotnet test Conformance/Surl.Conformance.UnitTests --filter "TestCategory!=Integration"` passes.
- [x] On Windows, a full upstream-case run still skips every admitted case `libtest` (no libtests binary there), so its passing-list check is unchanged.
- [x] `dotnet build Conformance/Surl.Conformance.UnitLibrary -warnaserror` is clean; 100% line and branch coverage, complexity at most 10, CRAP at most 30.

## Notes

The Linux verdicts come from BL-2339's CI run. Stage 3 (the `ftp`, `http-proxy`, `rtsp`, `imap`,
`smtp`, `mqtt` and `sftp` libtest cases) is not filed: ADR-0174 admits each "when its server row is
built"; file it after BL-2339 shows how stage 2 went.

Done 2026-12-03 (lane 3):
- Count: stage 2 is 231 cases; with stage 1's 4, `AdmittedNumbers` holds 235. `UpstreamTestCaseLibtestStagesTests` derives the set from the imported data (it replaces the test that pinned stage 1 alone).
- Skip-count pins: no fast test pins a `libtest` count from the imported data; the pass-rate statement tests check only the committed table, unchanged until BL-2339's Linux run. The Conformance fast tests pass (1,128).
- Windows full upstream-case run: 349 `skip libtest`, the same as the pass-rate table; of the 235 admitted, 234 skip `libtest` and test1512 skips `disabled-upstream`, which the selector checks first. The passing-list check passed. The run recorded test613 and test614 as `fail data`; neither is a libtest case or on the Windows list (613's read-only listing is BL-2322 and BL-2332).
- `Measure-CodeQuality.ps1 -Library Surl.Conformance.UnitLibrary`: 0 failing members. Full build: 0 warnings; fast tests: 32,078 passed.
- Choice: the /feature stages were run in the session without delegating, since the change is one literal list and its test; delegating would have cost tokens for no added check.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. The runner admits ADR-0174 stages 1 and 2 (235 libtest cases), pinned to the imported data by a fast test; BL-2339's Linux run gives the verdicts.
- 2026-12-03: Done -> Doing (parked by hand for a machine reboot; work complete, integration pending: rebase, full build and tests, then move to Done).
- 2026-12-03: Doing -> Done. Runner admits ADR-0174 stages 1 and 2 libtest cases; integrated after reboot
