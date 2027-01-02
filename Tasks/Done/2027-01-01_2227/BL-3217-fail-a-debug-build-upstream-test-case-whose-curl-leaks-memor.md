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
completed: 2026-12-31
---
# BL-3217 — Fail a Debug-build upstream test case whose curl leaks memory, as runtests does with TrackMemory

## Goal

A case played with the pinned Debug build fails when curl's memory dump shows a leak, as in upstream's runtests.

## Context

At tag `curl-8_21_0`, `runner.pm` sets `CURL_MEMDEBUG` to `%LOGDIR/memdump` and `runtests.pl` analyses it (`memanalyzer.pm`) after each case when the build has `TrackMemory`. Surl's runner does neither (ADR-0245, amendment 1; found by BL-3192).

## Acceptance criteria

- [x] The runner sets `CURL_MEMDEBUG` and fails a Debug-build case whose dump shows a leak, or an ADR says why the check is left out.

## Notes

- Implemented, not left out: the runner sets `CURL_MEMDEBUG` and judges the dump as `memanalyzer.pm` and `singletest_check` do, `<limits>` included (ADR-0245, amendment 2).
- Run on 2026-12-31 in Linux with the pinned Debug build standing in as the reference build too (a scratch copy of the pins): 1177 cases ran, 0 failed `memory`, `allocs` or `allocsize`. The 3 that failed are two stderr cases (481, 482: the build has no manual) and 762 (postcheck), none of them a Debug case. The libtest programs are not on this computer, so no libtest ran; no negative control was run end to end.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. A case played with a TrackMemory build fails on a leak or a broken allocation limit, as in runtests.
