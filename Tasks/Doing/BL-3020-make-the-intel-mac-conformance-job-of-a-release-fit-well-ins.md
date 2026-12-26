---
id: BL-3020
title: Make the Intel Mac conformance job of a release fit well inside its time limit
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-3015]
touches: [.github/workflows/release.yml]
requirement: none
created: 2026-12-25
completed:
---
# BL-3020 — Make the Intel Mac conformance job of a release fit well inside its time limit

## Goal

The `Conformance against the published osx-x64` job of `release.yml` runs every test it runs today and finishes in 25 minutes or less.

## Context

The job has a 45-minute limit. On 0.4.0-preview.35 (run 51752569464, job 160027811296) it took 41.5 minutes: building and `Surl.Conformance.UnitTests` 11 minutes (4 m 13 s of tests), `Surl.Conformance.CurlPort.UnitTests` 2 minutes, and `Surl.Conformance.UpstreamTestCases.UnitTests` 27 minutes (756 tests in 26 m 43 s). Find why the upstream test cases are so slow there before splitting the job. BL-3015 measures the same runner.

## Acceptance criteria

- [ ] The Notes say where the job's time goes on `macos-15-intel`, from a measurement there.
- [ ] A run of the changed job on `macos-15-intel` finishes in 25 minutes or less, named in the Notes.
- [ ] Every test the job ran before still runs, shown by equal totals; none is skipped or moved.
- [ ] The release job still needs the job to pass.

## Notes

## Log

- 2026-12-25: Created.
- 2026-12-26: Backlog -> Doing.
