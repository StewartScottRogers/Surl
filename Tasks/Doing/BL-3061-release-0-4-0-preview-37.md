---
id: BL-3061
title: Release 0.4.0-preview.37
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md, DOWNLOAD.md, README.md, Documentation/Product/Product-Overview.md]
requirement: NFR-002
created: 2026-12-27
completed:
---
# BL-3061 — Release 0.4.0-preview.37

## Goal

0.4.0-preview.37, the first version with the memcached stand-in, is on GitHub and nuget.org, and Surly has been told.

## Context

Work for the coordinating session, not a lane. Stewart approved the release on 2026-12-27 ("just do the release when you are ready"). Steps: `Documentation/Wiki/Running-The-Repository.md`, "Releasing". No Apple silicon build: `release.yml` leaves `osx-arm64` out (Stewart, 2026-12-23). The Arm platforms of Linux and Windows get releases rows for the first time (BL-3031).

## Acceptance criteria

- [ ] `Build and test (macos-latest)` and a trial release have passed on the code being tagged.
- [ ] The release rows are on `master`, merged with CI green on Windows, Linux and macOS, and the tag is on that merge commit.
- [ ] The files of the GitHub release all match `SHA256SUMS`, and its notes say what changed and that there is no Apple silicon build.
- [ ] The three packages of 0.4.0-preview.37 download from nuget.org.
- [ ] `DOWNLOAD.md`, `README.md` and `Product-Overview.md` name the new release.
- [ ] Surly has a `release` message with the tag and the commit, and a `done` reply to its memcached request.

## Notes

## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
