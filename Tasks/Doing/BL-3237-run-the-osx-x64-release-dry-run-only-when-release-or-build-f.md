---
id: BL-3237
title: Run the osx-x64 release dry run only when release or build files change
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release.yml]
requirement: none
created: 2027-01-01
completed:
---
# BL-3237 — Run the osx-x64 release dry run only when release or build files change

## Goal

A pull request or push runs the osx-x64 release dry-run jobs only when release or build files changed; a tag release still builds and tests osx-x64.

## Context

Stewart approved this on 2027-01-01. The dry run is in `.github/workflows/release.yml`, whose `pull_request` paths are wider than release and build files.

## Acceptance criteria

- [ ] The osx-x64 jobs are skipped on a dry run that changes no release or build file, and run on one that does.
- [ ] A tag run still includes every osx-x64 job.
- [ ] The workflow's header comment says which files count.

## Notes

## Log

- 2027-01-01: Created.
- 2027-01-01: Backlog -> Doing.
