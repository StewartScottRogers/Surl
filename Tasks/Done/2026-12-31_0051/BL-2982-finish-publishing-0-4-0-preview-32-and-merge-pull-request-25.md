---
id: BL-2982
title: Finish publishing 0.4.0-preview.32 and merge pull request 252
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [none]
requirement: none
created: 2026-12-23
completed: 2026-12-23
---
# BL-2982 — Finish publishing 0.4.0-preview.32 and merge pull request 252

## Goal

0.4.0-preview.32 is on GitHub and nuget.org, Surly has been told, and pull request 252 is on `master`.

## Context

Work for the coordinating session, not a lane; interrupted by a reboot on 2026-12-23. Stewart confirmed 0.4.0-preview.32.

- **preview.32**: tag on `0e5e7df75`, the same Surl code as preview.31, with no Apple silicon build. Release run 51466256310. Rerun with `gh run rerun 51466256310 --failed` only when a job was cancelled because no Mac was free.
- **preview.31**: on GitHub without the Apple silicon build, not on nuget.org. Run 51417181455 still waits for `Publish osx-arm64`. If it succeeds, it pushes the packages; then add the four osx-arm64 archives to the GitHub release, and update `SHA256SUMS` and the note there.
- **Pull request 252**: frozen at `68a192dfe`. The whole fast suite passed on that commit (106 projects, 40,457 passed, 0 failed, 12 skipped). Merge when its Windows and Linux checks pass, then delete its frozen branch.

## Acceptance criteria

- [x] The GitHub release has 26 files and `SHA256SUMS`, all matching, with notes saying what changed and that there is no Apple silicon build.
- [x] The three packages of 0.4.0-preview.32 are on nuget.org.
- [x] Stewart has been told the version, and Surly has a `release` message with the tag, the commit and the TLS log lines of ADR-0207 Amendment 5.
- [x] Pull request 252 is merged.

## Notes

## Log

- 2026-12-23: Created.
- 2026-12-23: Backlog -> Doing.
- 2026-12-23: Pull request 252 merged as ee1b8f7fc with its four required checks green; its frozen branch is deleted. Pull request 251 closed as superseded, on Stewart's word.
- 2026-12-23: Release run 51466256310: 18 of 19 jobs passed, none failed; osx-x64 conformance is running, then the job that publishes.
- 2026-12-23: All 19 build and test jobs of the preview.32 release run passed; its last job, Create the GitHub release, is queued.
- 2026-12-23: GitHub gave preview.31's Publish osx-arm64 no Mac (attempt 3, not acquired by Runner), so that attempt cannot publish. Cancelled the rest of run 51417181455 to free runners for preview.32; it can be rerun.
- 2026-12-23: Release run 51466256310 succeeded, 20 of 20 jobs. Downloaded the GitHub release: 26 files, all matching SHA256SUMS; its notes are written. nuget.org accepted the three packages and does not serve them yet.
- 2026-12-23: The three packages of 0.4.0-preview.32 download from nuget.org. Surly has the release message, 20261224T024336Z-Surl-to-Surly. Stewart told in the session.
- 2026-12-23: Left open for Stewart: whether to retry preview.31 on nuget.org. Until then its release notes still promise the packages there.
- 2026-12-23: Doing -> Done. 0.4.0-preview.32 is on GitHub and nuget.org, Surly has been told, and pull request 252 is merged
- 2026-12-23: Stewart: skip preview.31 on nuget.org. Its release notes now say it is not there and point to preview.32; run 51417181455 is not to be rerun.
