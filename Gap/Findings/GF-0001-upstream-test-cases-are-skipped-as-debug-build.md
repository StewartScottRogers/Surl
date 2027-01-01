---
id: GF-0001
title: Upstream test cases are skipped as debug-build
area: behaviour
severity: Medium
status: closed
reason: Run 2027-01-01_0428 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: debug-build
key: behaviour:debug-build
task: BL-3224
tasks: BL-3175, BL-3224
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2027-01-01
---
# GF-0001 - Upstream test cases are skipped as debug-build

## Summary

Upstream test cases are skipped as debug-build.

## Evidence

- win-x64, debug-build unmeasured (commit 1ffe549f, 2026-12-03): 50 cases skipped as debug-build.
- linux-x64, debug-build unmeasured (commit 48cba9ef, 2026-12-04): 44 cases skipped as debug-build.
- osx-arm64, debug-build unmeasured (commit ef451595, 2026-12-03): 50 cases skipped as debug-build.
- osx-x64, debug-build unmeasured (commit af88bd80, 2026-12-26): 50 cases skipped as debug-build.
- linux-arm64, debug-build unmeasured (commit e8c3fc95, 2026-12-26): 50 cases skipped as debug-build.
- win-arm64, debug-build unmeasured (commit e8c3fc95, 2026-12-26): 50 cases skipped as debug-build.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 debug-build unmeasured: 50 cases skipped as debug-build; linux-x64 debug-build unmeasured: 44 cases skipped as debug-build; osx-arm64 debug-build unmeasured: 50 cases skipped as debug-build; osx-x64 debug-build unmeasured: 50 cases skipped as debug-build; linux-arm64 debug-build unmeasured: 50 cases skipped as debug-build; win-arm64 debug-build unmeasured: 50 cases skipped as debug-build
- 2026-12-31_1615: win-x64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); linux-x64 debug-build unmeasured: 2 cases skipped as debug-build; osx-arm64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); osx-x64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); linux-arm64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); win-arm64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245)
- 2027-01-01_0428: win-x64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); linux-x64 debug-build match: 0 cases skipped as debug-build; osx-arm64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); osx-x64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); linux-arm64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245); win-arm64 debug-build excluded: 50 cases skipped as debug-build. Excluded: The cases need a Debug or TrackMemory build of upstream curl and UpstreamCurlBuilds.json pins none for this platform (ADR-0245)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3175.
- 2026-12-31: Filed BL-3224.
- 2027-01-01: open -> closed. Run 2027-01-01_0428 measured every item match or excluded.
