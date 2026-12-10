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
completed:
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

- [ ] The Log records the step timings of at least three recent `Publish osx-x64` jobs and where the time goes.
- [ ] `release.yml` is changed so the job does less work or the same work faster, and the change keeps every platform's fast tests run somewhere in CI (named in the Log).
- [ ] A dispatched `release.yml` run on the change passes, and its `Publish osx-x64` time is recorded in the Log beside the earlier ones.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
