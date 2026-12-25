---
id: BL-3013
title: Release 0.4.0-preview.35
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md, DOWNLOAD.md, README.md, Documentation/Product/Product-Overview.md]
requirement: none
created: 2026-12-24
completed:
---
# BL-3013 — Release 0.4.0-preview.35

## Goal

0.4.0-preview.35, carrying BL-3009 to BL-3012 and BL-3014, is on GitHub and nuget.org, and Surly has been told.

## Context

Work for the coordinating session, not a lane. Stewart approved the release on 2026-12-24 ("release 34") and, after preview.34 failed on macOS, chose on 2026-12-25 to release the fix as preview.35 ("35"). The tag `v0.4.0-preview.34` stays where it is, unused. Steps: `Documentation/Wiki/Running-The-Repository.md`, "Releasing". No Apple silicon build, as in preview.33: `release.yml` leaves `osx-arm64` out (Stewart, 2026-12-23), so the release rows are Windows and Linux only.

## Acceptance criteria

- [ ] `Build and test (macos-latest)` has passed on the code being tagged, BL-3014 included.
- [ ] The release rows are on `master`, merged with the four required checks green, and the tag is on that merge commit.
- [ ] The GitHub release has 26 files and `SHA256SUMS`, all matching, with notes that say what changed and that there is no Apple silicon build.
- [ ] The three packages of 0.4.0-preview.35 download from nuget.org.
- [ ] `DOWNLOAD.md`, `README.md` and `Product-Overview.md` name the new release.
- [ ] Surly has a `release` message with the tag and the commit.

## Notes

- Release run 51723814041 on tag `v0.4.0-preview.34` (`efe7370d2`) failed: `Fast tests osx-x64`, a real macOS fault, BL-3014. Nothing was published: no GitHub release, no package. The same test had failed in the optional macOS job of pull requests 261 and 263, which the coordinator had not looked at before tagging.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
