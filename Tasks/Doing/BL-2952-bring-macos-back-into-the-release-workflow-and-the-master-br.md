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
completed:
---
# BL-2952 — Bring macOS back into the release workflow and the master branch protection

## Goal

A Surl release again ships and tests its macOS binaries, and `master` again requires the macOS CI jobs before a merge.

## Context

Stewart asked on 2026-12-22 to skip macOS for now, because GitHub was not handing out macOS runners reliably (Release run
51123205361 lost its osx-arm64 job twice to "not acquired by Runner"). The commit "ci(release): leave macOS out until GitHub
hands out runners again" took the osx-x64 and osx-arm64 legs out of `.github/workflows/release.yml`, and the two macOS checks
were taken off `master`'s branch protection. Release 0.4.0-preview.29 therefore has no macOS files, so `install.sh` with no
version named fails on a Mac until a release with macOS files is the newest. Start when macOS jobs are being picked up again.

## Acceptance criteria

- [ ] `.github/workflows/release.yml` has its osx-x64 and osx-arm64 legs back in the publish, fast-tests, conformance and aot-consumer jobs, and the note saying macOS is left out is gone.
- [ ] A Release dry run passes with every macOS leg run, and Notes name its run ID.
- [ ] `gh api repos/StewartScottRogers/Surl/branches/master/protection` lists `Build and test (macos-latest)` and `Upstream test cases (macos-latest)` among the required checks.

## Notes

## Log

- 2026-12-22: Created.
- 2026-12-22: Backlog -> Doing.
