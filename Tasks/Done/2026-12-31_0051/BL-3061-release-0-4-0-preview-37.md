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
completed: 2026-12-27
---
# BL-3061 — Release 0.4.0-preview.37

## Goal

0.4.0-preview.37, the first version with the memcached stand-in, is on GitHub and nuget.org, and Surly has been told.

## Context

Work for the coordinating session, not a lane. Stewart approved the release on 2026-12-27 ("just do the release when you are ready"). Steps: `Documentation/Wiki/Running-The-Repository.md`, "Releasing". No Apple silicon build: `release.yml` leaves `osx-arm64` out (Stewart, 2026-12-23). The Arm platforms of Linux and Windows get releases rows for the first time (BL-3031).

## Acceptance criteria

- [x] `Build and test (macos-latest)` and a trial release have passed on the code being tagged.
- [x] The release rows are on `master`, merged with CI green on Windows, Linux and macOS, and the tag is on that merge commit.
- [x] The files of the GitHub release all match `SHA256SUMS`, and its notes say what changed and that there is no Apple silicon build.
- [x] The three packages of 0.4.0-preview.37 download from nuget.org.
- [x] `DOWNLOAD.md`, `README.md` and `Product-Overview.md` name the new release.
- [x] Surly has a `release` message with the tag and the commit, and a `done` reply to its memcached request.

## Notes

- 2026-12-27: Pull request 276 was replaced by 277: its trial release failed on a port test (BL-3062). 277 merged as `c7e67ca36`, whose files are the ones CI run 52174401349 and trial release run 52174401393 passed on. Tagged `v0.4.0-preview.37`; release run 52184562434.
- 2026-12-27: Release run 52184562434 passed on its second attempt, 21 of 21 jobs. In the first, macOS's own DSA returned a damaged signature to one SSH test (BL-3063). 26 of 26 files match `SHA256SUMS`; the Windows `surl` reports 0.4.0-preview.37 and served memcached; the three packages download from nuget.org. Surly told: messages 20261228T002737Z (release) and 20261228T002758Z (memcached done).
## Log

- 2026-12-27: Created.
- 2026-12-27: Backlog -> Doing.
- 2026-12-27: Doing -> Done. v0.4.0-preview.37 is on GitHub and nuget.org, checked, and Surly has been told
