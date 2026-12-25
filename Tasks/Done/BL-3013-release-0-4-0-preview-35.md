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
completed: 2026-12-25
---
# BL-3013 — Release 0.4.0-preview.35

## Goal

0.4.0-preview.35, carrying BL-3009 to BL-3012 and BL-3014, is on GitHub and nuget.org, and Surly has been told.

## Context

Work for the coordinating session, not a lane. Stewart approved the release on 2026-12-24 ("release 34") and, after preview.34 failed on macOS, chose on 2026-12-25 to release the fix as preview.35 ("35"). The tag `v0.4.0-preview.34` stays where it is, unused. Steps: `Documentation/Wiki/Running-The-Repository.md`, "Releasing". No Apple silicon build, as in preview.33: `release.yml` leaves `osx-arm64` out (Stewart, 2026-12-23), so the release rows are Windows and Linux only.

## Acceptance criteria

- [x] `Build and test (macos-latest)` has passed on the code being tagged, BL-3014 included.
- [x] The release rows are on `master`, merged with the four required checks green, and the tag is on that merge commit.
- [x] The GitHub release has 26 files and `SHA256SUMS`, all matching, with notes that say what changed and that there is no Apple silicon build.
- [x] The three packages of 0.4.0-preview.35 download from nuget.org.
- [x] `DOWNLOAD.md`, `README.md` and `Product-Overview.md` name the new release.
- [x] Surly has a `release` message with the tag and the commit.

## Notes

- Release run 51723814041 on tag `v0.4.0-preview.34` (`efe7370d2`) failed: `Fast tests osx-x64`, a real macOS fault, BL-3014. Nothing was published: no GitHub release, no package. The same test had failed in the optional macOS job of pull requests 261 and 263, which the coordinator had not looked at before tagging.
- Mac evidence: `Build and test (macos-latest)` passed on `c0b151cc0` (run 51736180591, attempt 2), whose code is identical to the tagged commit's; the job of pull request 264 got no Mac. `Fast tests osx-x64` passed on the tagged commit itself.
- Pull request 264 merged as `6aa19e5e1`, tagged `v0.4.0-preview.35`. Release run 51752569464: attempt 1 lost `Fast tests osx-x64` to its 45-minute limit with no test failed, attempt 2 passed it in 43 minutes; 20 of 20 jobs green. BL-3015 is filed for the limit.
- Checked on 2026-12-25: 26 of 26 files match `SHA256SUMS`, the Windows `surl` reports 0.4.0-preview.35, and the three packages download from nuget.org.
- Surly told: message 20261225T104520Z.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-25: Doing -> Done. v0.4.0-preview.35 is on GitHub and nuget.org, checked, and Surly has been told.
