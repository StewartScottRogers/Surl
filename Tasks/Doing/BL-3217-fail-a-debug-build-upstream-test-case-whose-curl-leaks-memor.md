---
id: BL-3217
title: Fail a Debug-build upstream test case whose curl leaks memory, as runtests does with TrackMemory
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-31
completed:
---
# BL-3217 — Fail a Debug-build upstream test case whose curl leaks memory, as runtests does with TrackMemory

## Goal

A case played with the pinned Debug build fails when curl's memory dump shows a leak, as in upstream's runtests.

## Context

At tag `curl-8_21_0`, `runner.pm` sets `CURL_MEMDEBUG` to `%LOGDIR/memdump` and `runtests.pl` analyses it (`memanalyzer.pm`) after each case when the build has `TrackMemory`. Surl's runner does neither (ADR-0245, amendment 1; found by BL-3192).

## Acceptance criteria

- [ ] The runner sets `CURL_MEMDEBUG` and fails a Debug-build case whose dump shows a leak, or an ADR says why the check is left out.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
