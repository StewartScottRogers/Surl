---
id: BL-3194
title: Pass upstream's AWS SigV4 cases 439 and 3222 with the Debug build on linux-x64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3194 — Pass upstream's AWS SigV4 cases 439 and 3222 with the Debug build on linux-x64

## Goal

Upstream cases 439 and 3222 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). Both played with the pinned Debug build. Line 3 of <protocol> differs: the Authorization header's credential date is 20261231, the run's day, where the case expects 19700101; the server half then read no request head. The cause is not known.

## Acceptance criteria

- [ ] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
