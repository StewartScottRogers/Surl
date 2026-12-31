---
id: BL-3192
title: Count TrackMemory as present in an upstream curl build that lists Debug
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitLibrary, Conformance/Surl.Conformance.UnitTests, Gap/Baselines, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3192 — Count TrackMemory as present in an upstream curl build that lists Debug

## Goal

`UpstreamCurlBuildFeatures` gives a build `TrackMemory` as runtests at tag `curl-8_21_0` does, so case 96 is played with the pinned Debug build or skipped for a true reason.

## Context

Upstream's `tests/runtests.pl` (tag `curl-8_21_0`) sets `$feature{"TrackMemory"} = $feat =~ /\bDebug/`, so a build whose features list `Debug` has `TrackMemory`. Surl derives it only from a `TrackMemory` word, and ADR-0245 says no pinned build has it, so `behaviour-exclusions.json` excludes one `linux-x64` `debug-build` case (96). Found by BL-3177.

## Acceptance criteria

- [x] `UpstreamCurlBuildFeatures.For` gives `TrackMemory` for a build listing `Debug`, or an ADR says why not, measured with the pinned Debug build.
- [x] ADR-0245's statement and the `linux-x64` `debug-build` exclusion agree with that.

## Notes

- Measured in WSL with the pinned Debug build (SHA-256 checked): `CURL_MEMDEBUG=<file> curl --version` writes the memory dump.
- Cases 96 and 558 name no server, so on `linux-x64` they now skip `no-server-half` (ADR-0245, amendment 1). The `linux-x64` pass-rate row still counts them `debug-build` until a CI run measures it again.
- Coverage: 0 failing members in `Surl.Conformance.UnitLibrary` and `Surl.Conformance.UpstreamTestCases.UnitLibrary`.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. A build listing Debug has TrackMemory; cases 96 and 558 skip no-server-half on linux-x64.
