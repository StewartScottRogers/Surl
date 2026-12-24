---
id: BL-2952
title: Bring macOS back into the release workflow and the master branch protection
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release.yml]
requirement: none
created: 2026-12-22
completed: 2026-12-23
---
# BL-2952 — Bring macOS back into the release workflow and the master branch protection

## Goal

A Surl release again ships and tests its macOS binaries, and whether `master` requires the macOS CI jobs before a merge is decided.

## Context

Stewart asked on 2026-12-22 to skip macOS for now, because GitHub was not handing out macOS runners reliably (Release run
51123205361 lost its osx-arm64 job twice to "not acquired by Runner"). The commit "ci(release): leave macOS out until GitHub
hands out runners again" took the osx-x64 and osx-arm64 legs out of `.github/workflows/release.yml`, and the two macOS checks
were taken off `master`'s branch protection. Release 0.4.0-preview.29 therefore has no macOS files, so `install.sh` with no
version named fails on a Mac until a release with macOS files is the newest. Start when macOS jobs are being picked up again.

## Acceptance criteria

- [x] `.github/workflows/release.yml` has its osx-x64 and osx-arm64 legs back in the publish, fast-tests, conformance and aot-consumer jobs, and the note saying macOS is left out is gone.
- [x] A Release dry run passes with every macOS leg run, and Notes name its run ID.
- [x] Stewart has decided whether `master` requires `Build and test (macos-latest)` and `Upstream test cases (macos-latest)` again. (Was: both are required. Changed on 2026-12-23 by Stewart's decision; see Notes.)

## Notes

- 2026-12-22: 2807a008b put the macOS legs back and Release run 51229072537 was dispatched on it. Every Windows, Linux and osx-x64 job passed, and so did Publish osx-arm64. AOT consumer osx-arm64 and Conformance osx-arm64 were cancelled after about 90 minutes: 'not acquired by Runner', 'capacity constraints'. Attempt 2 reruns only those two.
- The legs were taken out again so a release cannot get stuck on them. When attempt 2 passes, revert the commit that did so. Then add the two macOS checks to master's protection, which both need macos-latest (Apple silicon) runners.
- 2026-12-22: Release run 51229072537 passed on attempt 3 with every macOS leg run, and the legs are back in release.yml. osx-arm64 jobs that got a runner waited 16 to 35 minutes; three attempts got none after 55 to 97 minutes. Left: whether master requires the two macOS checks again while runners are this scarce, which is Stewart's call because Stewart had them taken off.
- 2026-12-23: Stewart decided: keep the macOS checks optional on `master`. They still run on every pull request. Apple silicon runners were still scarce: Release run 51263326996 lost two osx-arm64 jobs to "not acquired by Runner". `master`'s protection was not changed.

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
- 2026-12-22: Doing -> Blocked. Waiting for run:51229072537 (release), attempt 2: GitHub has no Apple silicon runners to give
- 2026-12-22: Still Blocked. Run 51229072537 passed; waiting for Stewart to say whether master requires the macOS checks again.
- 2026-12-23: Blocked -> Doing.
- 2026-12-23: Doing -> Done. macOS is back in release.yml; Stewart keeps the macOS checks optional on master
