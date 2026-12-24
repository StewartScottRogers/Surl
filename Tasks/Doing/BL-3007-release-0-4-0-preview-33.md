---
id: BL-3007
title: Release 0.4.0-preview.33
priority: High
assignee: Claude
pipeline: direct
depends-on: [BL-3005, BL-3006]
touches: [Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md, DOWNLOAD.md, README.md, Documentation/Product/Product-Overview.md]
requirement: none
created: 2026-12-24
completed:
---
# BL-3007 — Release 0.4.0-preview.33

## Goal

0.4.0-preview.33, carrying the fixes made since preview.32, is on GitHub and nuget.org, and Surly has been told.

## Context

Work for the coordinating session, not a lane. Stewart approved it on 2026-12-24 ("release 33"), after the merge that carries BL-3005 and BL-3006. Steps: `Documentation/Wiki/Running-The-Repository.md`, "Releasing". No Apple silicon build, as in preview.32: `release.yml` leaves `osx-arm64` out (Stewart, 2026-12-23), so the release rows are Windows and Linux only.

## Acceptance criteria

- [ ] The release rows are on `master`, merged with the four required checks green, and the tag is on that merge commit.
- [ ] The GitHub release has 26 files and `SHA256SUMS`, all matching, with notes that say what changed, that a `wireguard://` URL with no client now exits 2, and that there is no Apple silicon build.
- [ ] The three packages of 0.4.0-preview.33 download from nuget.org.
- [ ] `DOWNLOAD.md`, `README.md` and `Product-Overview.md` name the new release.
- [ ] Surly has a `release` message with the tag, the commit and which of its reports are fixed.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
