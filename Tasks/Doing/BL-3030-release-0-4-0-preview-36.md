---
id: BL-3030
title: Release 0.4.0-preview.36
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md, DOWNLOAD.md, README.md, Documentation/Product/Product-Overview.md]
requirement: none
created: 2026-12-26
completed:
---
# BL-3030 — Release 0.4.0-preview.36

## Goal

0.4.0-preview.36, the first version with the syslog collector, is on GitHub and nuget.org, and Surly has been told.

## Context

Work for the coordinating session, not a lane. Stewart approved the release on 2026-12-26. Steps: `Documentation/Wiki/Running-The-Repository.md`, "Releasing". No Apple silicon build, as in preview.35: `release.yml` leaves `osx-arm64` out (Stewart, 2026-12-23), so the release rows are Windows, Linux and, for the first time, Intel Mac (BL-3028).

## Acceptance criteria

- [ ] `Build and test (macos-latest)` has passed on the code being tagged.
- [ ] The release rows are on `master`, merged with CI green on Windows, Linux and macOS, and the tag is on that merge commit.
- [ ] The files of the GitHub release all match `SHA256SUMS`, and its notes say what changed and that there is no Apple silicon build.
- [ ] The three packages of 0.4.0-preview.36 download from nuget.org.
- [ ] `DOWNLOAD.md`, `README.md` and `Product-Overview.md` name the new release.
- [ ] Surly has a `release` message with the tag and the commit, and a `done` reply to its syslog request.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
