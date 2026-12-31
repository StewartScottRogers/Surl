---
id: BL-3195
title: Record the proxy [DISCONNECT] line upstream cases 503 and 1509 expect on linux-x64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3195 — Record the proxy [DISCONNECT] line upstream cases 503 and 1509 expect on linux-x64

## Goal

Upstream cases 503 and 1509 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). curl exits 0; the proxy part differs: the case expects a [DISCONNECT] line that the recorded proxy log lacks.

## Acceptance criteria

- [ ] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
