---
id: BL-3015
title: Make the Intel Mac fast tests of a release fit well inside their time limit
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [.github/workflows/release.yml, Foundation/Surl.Networking.UnitTests, Foundation/Surl.Output.UnitTests]
requirement: none
created: 2026-12-25
completed:
---
# BL-3015 — Make the Intel Mac fast tests of a release fit well inside their time limit

## Goal

The `Fast tests osx-x64` job of `release.yml` runs every fast test it runs today and finishes with ample time to spare, so a slow machine no longer stops a release.

## Context

The job has a 45-minute limit. On 0.4.0-preview.33 it took 36 minutes; on 0.4.0-preview.35 (run 51752569464) the first attempt was cut off at 45 with no test failed and 88 of 106 projects done, and the second took 43.

Measured from the logs of jobs 159767995315, 159896562269 and 159988632990: building takes 8 to 15 minutes. `Surl.Networking.UnitTests` and `Surl.Output.UnitTests` take 17 to 19 minutes each on Intel, and the Networking tests take under 2 minutes on Apple silicon. Why Intel is so much slower is not known; find that first, then split the job if it is still needed. Raising the limit alone is not the answer.

## Acceptance criteria

- [ ] The Notes say why the Networking and Output tests take 17 to 19 minutes on an Intel Mac, from a measurement there.
- [ ] A run of the changed job on `macos-15-intel` finishes in 25 minutes or less for each leg, named in the Notes.
- [ ] Every test the job ran before still runs, shown by equal totals; none is skipped or moved to `Integration` to save time.
- [ ] The release job still needs every leg to pass.

## Notes

## Log

- 2026-12-25: Created.
- 2026-12-25: Backlog -> Doing.
