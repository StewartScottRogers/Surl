---
id: BL-3020
title: Make the Intel Mac conformance job of a release fit well inside its time limit
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3015]
touches: [.github/workflows/release.yml]
requirement: none
created: 2026-12-25
completed:
---
# BL-3020 — Make the Intel Mac conformance job of a release fit well inside its time limit

## Goal

The `Conformance against the published osx-x64` job of `release.yml` runs every test it runs today and finishes in 25 minutes or less.

## Context

The job has a 45-minute limit. On 0.4.0-preview.35 (run 51752569464, job 160027811296) it took 41.5 minutes: building and `Surl.Conformance.UnitTests` 11 minutes (4 m 13 s of tests), `Surl.Conformance.CurlPort.UnitTests` 2 minutes, and `Surl.Conformance.UpstreamTestCases.UnitTests` 27 minutes (756 tests in 26 m 43 s). Find why the upstream test cases are so slow there before splitting the job. BL-3015 measures the same runner.

## Acceptance criteria

- [ ] The Notes say where the job's time goes on `macos-15-intel`, from a measurement there.
- [ ] A run of the changed job on `macos-15-intel` finishes in 25 minutes or less, named in the Notes.
- [ ] Every test the job ran before still runs, shown by equal totals; none is skipped or moved.
- [ ] The release job still needs the job to pass.

## Notes

State on 2026-12-26: waiting for the measurement run.

**From the logs of run 51752569464.** The upstream test-case step is one long test, `UpstreamTestCasesAgainstSurlTests.RunAsync_EveryCaseWithAComposedServerHalf_WritesOneResultLinePerCase`, which plays the cases four at a time (one per core) and passed in each job. `Surl.Conformance.UpstreamTestCases.UnitTests` took 26 m 43 s on osx-x64, 1 m 5 s on win-arm64, 43 s on linux-x64 and 34 s on linux-arm64; the one test takes 1 m 11 s on `macos-latest` (arm64, ci.yml). There is no `upstream-test-cases-passing.osx-x64.txt`, so on this runner no case that fails or times out fails the job, and no results file is uploaded: the log does not say where the time goes. The step needs no published binary (it does not read `SURL_EXECUTABLE`). The other two steps took 11 minutes (6 m 38 s of them building) and 2 minutes.

**Measurement run.** Run 52001192615, `release` on `factory/bl-3020-measure`: a `release.yml` holding only a `measure` job on `macos-15-intel` (no release, pack or publish step, so it cannot publish), and a temporary stopwatch around each case's phases. It plays the cases with parallelism 4 (as today), 16 and 32. Each job's `Summary` step prints the time per phase, the curl exit codes and the 60 slowest cases; the artifacts `measured-<parallelism>` hold `case-times.tsv`, the results, failures and timeout files, the trx file and a process listing each minute.

**Next.** Read the run; fix the cause (or split the job); verify with the second and last dispatch of the 12-hour window, comparing totals (756 tests in this project, 952 and 959 in the other two) and the case results. Never merge `factory/bl-3020-measure`.

## Log

- 2026-12-25: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:52001192615 (release)
- 2026-12-26: Blocked -> Doing.
