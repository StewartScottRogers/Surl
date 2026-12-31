---
id: GF-0011
title: Upstream test cases are skipped as unparsable
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: unparsable
key: behaviour:unparsable
task: BL-3185
tasks: BL-3185
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
---
# GF-0011 - Upstream test cases are skipped as unparsable

## Summary

Upstream test cases are skipped as unparsable.

## Evidence

- win-x64, unparsable unmeasured (commit 1ffe549f, 2026-12-03): 4 cases skipped as unparsable.
- linux-x64, unparsable unmeasured (commit 48cba9ef, 2026-12-04): 4 cases skipped as unparsable.
- osx-arm64, unparsable unmeasured (commit ef451595, 2026-12-03): 4 cases skipped as unparsable.
- osx-x64, unparsable unmeasured (commit af88bd80, 2026-12-26): 4 cases skipped as unparsable.
- linux-arm64, unparsable unmeasured (commit e8c3fc95, 2026-12-26): 4 cases skipped as unparsable.
- win-arm64, unparsable unmeasured (commit e8c3fc95, 2026-12-26): 4 cases skipped as unparsable.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 unparsable unmeasured: 4 cases skipped as unparsable; linux-x64 unparsable unmeasured: 4 cases skipped as unparsable; osx-arm64 unparsable unmeasured: 4 cases skipped as unparsable; osx-x64 unparsable unmeasured: 4 cases skipped as unparsable; linux-arm64 unparsable unmeasured: 4 cases skipped as unparsable; win-arm64 unparsable unmeasured: 4 cases skipped as unparsable
- 2026-12-31_1615: win-x64 unparsable match: 0 cases skipped as unparsable; linux-x64 unparsable match: 0 cases skipped as unparsable; osx-arm64 unparsable match: 0 cases skipped as unparsable; osx-x64 unparsable match: 0 cases skipped as unparsable; linux-arm64 unparsable match: 0 cases skipped as unparsable; win-arm64 unparsable match: 0 cases skipped as unparsable

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3185.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
