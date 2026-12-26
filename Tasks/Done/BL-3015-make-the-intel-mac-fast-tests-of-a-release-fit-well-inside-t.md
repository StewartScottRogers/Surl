---
id: BL-3015
title: Make the Intel Mac fast tests of a release fit well inside their time limit
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release.yml, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Output.UnitTests]
requirement: none
created: 2026-12-25
completed: 2026-12-26
---
# BL-3015 — Make the Intel Mac fast tests of a release fit well inside their time limit

## Goal

The `Fast tests osx-x64` job of `release.yml` runs every fast test it runs today and finishes with ample time to spare, so a slow machine no longer stops a release.

## Context

The job has a 45-minute limit. On 0.4.0-preview.33 it took 36 minutes; on 0.4.0-preview.35 (run 51752569464) the first attempt was cut off at 45 with no test failed and 88 of 106 projects done, and the second took 43.

Measured from the logs of jobs 159767995315, 159896562269 and 159988632990: building takes 8 to 15 minutes. `Surl.Networking.UnitTests` and `Surl.Output.UnitTests` take 17 to 19 minutes each on Intel, and the Networking tests take under 2 minutes on Apple silicon. Why Intel is so much slower is not known; find that first, then split the job if it is still needed. Raising the limit alone is not the answer.

## Acceptance criteria

- [x] The Notes say why the Networking and Output tests take 17 to 19 minutes on an Intel Mac, from a measurement there.
- [x] A run of the changed job on `macos-15-intel` finishes in 25 minutes or less for each leg, named in the Notes.
- [x] Every test the job ran before still runs, shown by equal totals; none is skipped or moved to `Integration` to save time.
- [x] The release job still needs every leg to pass.

## Notes

The cause was measured and the change verified on 2026-12-26.

**Measurement.** Run 51906559773 (`release` on `factory/bl-3015-measure`, a `release.yml` holding only a measuring job) on `macos-15-intel`: 4 cores, 106 test projects. All four jobs are marked failed only because their last step, which summarised durations, could not read a result with no duration; every build and test step completed with no test failed, and the figures below come from the jobs' trx files, samples and process listings. Variants: `baseline` (whole suite, old Output tests), `alone` (Output, then Networking, each with the machine to itself), `fixed` (whole suite, Output tests yielding once per write), `nospin` (`fixed` with thread pool spin-waiting off).

| Wall time | alone | baseline | fixed | nospin |
| --- | --- | --- | --- | --- |
| Networking (838 tests) | 12 m 2 s | 18 m 13 s | 27 m 4 s | 20 m 58 s |
| Output (109 tests) | 39 s | 18 m 14 s | 10 m 51 s | 10 m 50 s |

**Cause, Networking: macOS keychain work in `securityd`, so the time is the tests' own.** Alone, 170 of its tests take over 1 s and 126 over 10 s (sum 2,885 s across 4 parallel workers); the slow ones are those that make, load or use certificates. `securityd` used 230 to 290% CPU of the 4 cores throughout the run alone and had 80 CPU-minutes by the end of a whole-suite run, with load averages of 80 to 180. The testhost samples show `SecKeychainItemImport`, `SecKeychainCreate`, `SecKeychainDelete` and `SecTrustEvaluate` calls. Turning spin-waiting off does not remove it.

**Cause, Output: `Thread.Yield` made while holding the log's lock, on that loaded machine.** `CharByCharWriter` yielded after every character (about a million times). Yielding once per write (6,400 per Verbose or Info test, 400 per thread) still took 651 s for those tests and 163 s for the two Trace tests (100 per thread): about 1.6 s per yield, and in proportion to the number of yields. So once-per-write (commit 37d807145, this task's first guess) was not enough, and the writer now never yields. The 16 exchanges run on threads of their own behind a `Barrier` (`ConcurrentExchangeThreads`). Checked by removing the locks in `VerboseExchangeLog` and `TraceExchangeLog` and running the four tests 25 times: the old writer caught it in 98 of 100 test runs, the new one in 100 of 100.

**Change.** The Output tests above, and `release.yml`'s `fast-tests` job: `osx-x64` runs as three legs, `networking`, `protocols` (test projects under `Protocols/`) and `others` (every other test project of `Surl.slnx`); the Arm legs run the whole solution as before. `release` still `needs: [publish, fast-tests, conformance, pass-rate, pack, aot-consumer]`, and `needs` on a matrix job waits for every leg.

**Totals.** On `macos-15-intel` before the change: 106 projects, 40,661 tests (40,587 passed, 74 skipped) in each of the baseline, fixed and release run 51752569464. On Windows after it: the whole suite 106 projects, 40,661; the three shards 1 + 61 + 44 projects, 838 + 24,848 + 14,975 = 40,661.

**Verification.** Run 51965871291 (`release` on `factory/bl-3015-verify`, commit 302e738e7: the `fast-tests` job identical to the landed one and nothing else, so it could not publish), success, 2026-12-26. Job times, start to end:

| Leg | Job | Time | Build | Projects | Passed | Skipped | Total |
| --- | --- | --- | --- | --- | --- | --- | --- |
| osx-x64 (networking) | 160669382137 | 15 m 15 s | 1 m 13 s | 1 | 798 | 40 | 838 |
| osx-x64 (protocols) | 160669382202 | 12 m 28 s | 6 m 29 s | 61 | 24,845 | 3 | 24,848 |
| osx-x64 (others) | 160669382303 | 21 m 12 s | 9 m 1 s | 44 | 14,944 | 31 | 14,975 |
| win-arm64 (all) | 160669381912 | 6 m 25 s | 3 m 1 s | 106 | 40,649 | 12 | 40,661 |
| linux-arm64 (all) | 160669382239 | 6 m 29 s | 3 m 2 s | 106 | 40,619 | 42 | 40,661 |

The three `osx-x64` legs add up to 106 projects, 40,587 passed, 74 skipped, 40,661 total, no test failed: the same figures as before the change. The Output tests took 3 s there and the Networking tests 13 m 33 s.

**Branches no longer needed** (not deleted): `factory/bl-3015-measure`, `-verify`, `-work`, `-work2`. Never merge `-measure` or `-verify`.

**Follow-up.** BL-3020: the osx-x64 conformance job took 41.5 of its 45 minutes. BL-3021: the keychain work of the Networking tests.

## Log

- 2026-12-25: Created.
- 2026-12-25: Backlog -> Doing.
- 2026-12-25: Doing -> Blocked. Waiting for run:51906559773 (release)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Blocked. Waiting for run:51965871291 (release)
- 2026-12-26: Blocked -> Doing.
- 2026-12-26: Doing -> Done. The osx-x64 release fast tests run as three legs of 25 minutes or less, with the same 40,661 tests (run 51965871291)
