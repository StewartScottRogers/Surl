---
id: BL-3166
title: Leave audit commits out of the Gource render fingerprint
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/gource.yml]
requirement: none
created: 2026-12-30
completed:
---
# BL-3166 — Leave audit commits out of the Gource render fingerprint

## Goal

A commit that is only on the `audit` branch never makes `gource.yml` render.

## Context

BL-3164 stopped a push to `audit` from starting a run, but the `decide` job's fingerprint still counts `audit`
commits, so the next hourly run may render only because a finding was moved.

## Acceptance criteria

- [ ] The `decide` job of `.github/workflows/gource.yml` leaves the `audit` branch's commits out of its fingerprint, as it leaves out `gource` and `board`.
- [ ] The file parses as YAML and its header comment is true.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
