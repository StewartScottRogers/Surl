---
id: BL-2568
title: Keep the release workflow's osx-x64 publish job inside its time limit
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release.yml]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2568 — Keep the release workflow's osx-x64 publish job inside its time limit

## Goal

The `Publish osx-x64` job in `.github/workflows/release.yml` finishes well inside its `timeout-minutes: 45`, so a slow Intel macOS runner no longer cancels a merge pull request's CI.

## Context

On 2026-12-10, PR #202's `Publish osx-x64` job (run 48639820681, job 149508019076) was cancelled at the 45-minute limit
during its `Fast tests` step, after Publish, the smoke tests and keeping the binary had all passed. The eight runs before it
took 16 to 40 minutes (job ids 149367669648, 149348404162, 149262436055, 149065300371, 148941884113, 148885502340,
148859305989), so the job sits close to its limit on the slower Intel runners. The `Fast tests` step there runs
`dotnet test -c Release` without `--no-build`, rebuilding the solution after the native publish, while `ci.yml` already
runs the fast tests on `macos-latest`. Find where the time goes (step timings from `gh api .../jobs/<id>`), then cut it,
for example by building once and testing with `--no-build`, or by running the release fast tests only where `ci.yml`
does not already cover the platform. Do not just raise `timeout-minutes` unless the measurements show the work itself
needs it, and say why in the Log.

## Acceptance criteria

- [x] The Log records the step timings of at least three recent `Publish osx-x64` jobs and where the time goes.
- [x] `release.yml` is changed so the job does less work or the same work faster, and the change keeps every platform's fast tests run somewhere in CI (named in the Log).
- [x] A dispatched `release.yml` run on the change passes, and its `Publish osx-x64` time is recorded in the Log beside the earlier ones.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Started 22:17 UTC by a subagent. Step timings (seconds) of `Publish osx-x64` jobs, from `gh api .../jobs/<id>`:
  | job | total | setup-dotnet | Publish | Publish surl-mcp | Fast tests |
  | 149508019076 (PR #202, cancelled) | 2727 | 35 | 677 | 383 | 1578+ (cancelled at the limit) |
  | 149367669648 | 1542 | 44 | 574 | 307 | 580 |
  | 149348404162 | 1393 | 24 | 532 | 264 | 523 |
  | 149262436055 | 2413 | 25 | 591 | 279 | 1476 |
  | 149065300371 | 985 | 23 | 398 | 162 | 368 |
  | 148941884113 | 1126 | 30 | 365 | 212 | 480 |
  | 148885502340 | 1586 | 45 | 518 | 275 | 706 |
  The two native publishes take 9 to 18 minutes and are steady; the fast tests (which rebuild the whole solution, as `dotnet test` without `--no-build`) take 6 to 26 minutes and are the variance that pushed the job over 45. The limit is not raised: publish plus smoke tests alone finish in about 17 minutes at worst, so the work does not need more time.
- 2026-12-10: Change: the fast tests moved out of the `publish` job into a `fast-tests` job beside it (win-arm64, linux-arm64, osx-x64: the same three legs as before), which builds once (`dotnet build -c Release`) and tests with `--no-build`; `release` now needs it. The two run in parallel, so each is inside 45 minutes on its own and a slow test run no longer cancels a publish. Fast tests stay on every platform: windows-latest, ubuntu-latest and macos-latest in ci.yml's `test` job, and win-arm64, linux-arm64 and osx-x64 in release.yml's `fast-tests` job.
- 2026-12-10: Doing -> Blocked. Waiting for run:48661015905 (release.yml on factory/phase-1); the coordinator records its osx-x64 times
- 2026-12-10: Coordinator: run 48661015905 (release.yml on factory/phase-1 at 4d9fe985d) concluded success. Publish osx-x64 took 1175 s (22:21:47Z to 22:41:22Z, 19.6 min) and the new Fast tests osx-x64 job 1034 s (22:24:10Z to 22:41:24Z, 17.2 min), each well inside 45 minutes, against 985 to 2727 s for the old combined job above.
- 2026-12-10: Blocked -> Doing. Run 48661015905 completed
- 2026-12-10: Doing -> Done. Fast tests moved to their own job; osx-x64 publish 19.6 min and fast tests 17.2 min in run 48661015905
