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
completed: 2026-12-26
---
# BL-3020 — Make the Intel Mac conformance job of a release fit well inside its time limit

## Goal

The `Conformance against the published osx-x64` job of `release.yml` runs every test it runs today and finishes in 25 minutes or less.

## Context

The job has a 45-minute limit. On 0.4.0-preview.35 (run 51752569464, job 160027811296) it took 41.5 minutes: building and `Surl.Conformance.UnitTests` 11 minutes (4 m 13 s of tests), `Surl.Conformance.CurlPort.UnitTests` 2 minutes, and `Surl.Conformance.UpstreamTestCases.UnitTests` 27 minutes (756 tests in 26 m 43 s). Find why the upstream test cases are so slow there before splitting the job. BL-3015 measures the same runner.

## Acceptance criteria

- [x] The Notes say where the job's time goes on `macos-15-intel`, from a measurement there.
- [x] A run of the changed job on `macos-15-intel` finishes in 25 minutes or less, named in the Notes.
- [x] Every test the job ran before still runs, shown by equal totals; none is skipped or moved.
- [x] The release job still needs the job to pass.

## Notes

State on 2026-12-26: the fix is on `factory/phase-1` and verified; "Compared" below has the last check.

**Cause.** `ImapCustomFetchCasesRepeatTests` and `SftpCorruptedKnownHostsCaseRepeatTests` each play their cases twenty
times, and every round made a new `CaseRun` whose `RunAllAsync` generated the run's certificates and imported them again.
On `macos-15-intel` every import goes through `securityd` (100 to 300% CPU in the process listings), and each took about
18 minutes (18 m 18 s and 18 m 15 s at today's parallelism). Rounds started about 50 s apart while their cases took 0.1 to
0.5 s. The two ran beside each other and set the length of the step. The earlier note here that the step was "one long
test" was wrong.

**Measurement** (run 52001192615, `measured-*` artifacts; parallelism 4 is today's):

| Parallelism | The whole-corpus test | Each repeat test | Test step, 756 tests |
| ---: | --- | --- | --- |
| 4 | 4 m 32 s | 18 m 18 s | 18 m 25 s |
| 16 | 5 m 35 s | 28 m 30 s | 28 m 38 s |
| 32 | 4 m 10 s | 21 m 30 s | 21 m 38 s |

Cases themselves are not slow: 593 case-seconds in all at 4, none over 30 s. Over 5 s: 10, of 1418 case runs; curl exit 28
(9 case runs, 45 s) are upstream's own timeout cases. Results and passing lists (1336 lines) were byte for byte the same at
4, 16 and 32. Parallelism is left as it is: raising it gains nothing.

**Fix** (on `factory/bl-3020-verify`, not yet on `factory/phase-1`). A `CaseRun` makes its certificates on its first run
and keeps them; each repeat test uses one `CaseRun` and deletes the case folders after each round, so every round still
has fresh folders, servers and connections. Neither flake they guard depends on new certificates or a new host key
(BL-2337: two writes of one IMAP reply; BL-2351: one SSH key exchange in 256). `release.yml`'s conformance job uploads
its case results as `upstream-test-case-results-<rid>`; the name keeps it out of the release's `surl-*` download.
The missing `osx-x64` passing list is BL-3028. Local: build and format clean, fast suite 40,849 passed, 12 skipped;
`Surl.Conformance.UpstreamTestCases.UnitTests` whole, 756 passed in 26 s.

**Before and after on `macos-15-intel`**, `Conformance against the published osx-x64`:

| | Run | Job | Upstream test-case step | Tests (three steps) |
| --- | --- | --- | --- | --- |
| Before | 51752569464 | 41.5 min | 27 min | 952, 959, 756 |
| After | 52007675891 (dry run, success; release job skipped) | 18.2 min | 342 s | 952, 959, 756 |

**Case results not yet compared.** Run 52007675891 uploaded no results file: the test writes its result files beside its
assembly, not into `--results-directory`, and the upload step only warned. The step now takes them from there, fails when
it finds none, and is skipped when the tests never ran. Checked locally with the workflow's command: the test reports
writing to `bin\Release\net10.0\upstream-test-case-results.win-x64.txt`. The corrected step has not yet run in CI.

**What to compare.** In the `release` dry run of the next factory merge pull request:

1. Job `Conformance against the published osx-x64` succeeds in 25 minutes or less, and its three steps report 952, 959
   and 756 tests (later commits may add tests; none may be fewer).
2. `gh run download <run> -n upstream-test-case-results-osx-x64`; its `upstream-test-case-results.osx-x64.txt`
   (2013 lines in the baseline) has SHA-256
   `1E32721049A9AF4492EBE0AB76904B5DB604A4BB7856C036562229A0B47A18B9`.
3. The baseline is the same file from `gh run download 52001192615 -n measured-4` (GitHub keeps it 90 days). If the
   hashes differ, compare the two line by line: a case that passed there and does not now is a regression of this change
   unless a commit since explains it.

The totals were equal in run 52007675891 (952, 959, 756); the third box is left open until the case results are
compared too. Then tick it and move the task to Done.

**Compared** (run 52016721896, the `Release` dry run of pull request 268). `Conformance against the published osx-x64`
succeeded in 18.0 minutes. `upstream-test-case-results.osx-x64.txt` has the baseline's SHA-256 and 2013 lines, and the passing
list (1336 lines) is the same too. The three steps ran 958, 959 and 756 tests with 0 failed; the 6 more than 952 are the
syslog client and recipe tests of BL-3027.

## Log

- 2026-12-25: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:52001192615 (release)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:52007675891 (release)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for the case results of the next factory merge pull request's release dry run
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Done. The Intel Mac conformance job takes 18 minutes with identical case results
