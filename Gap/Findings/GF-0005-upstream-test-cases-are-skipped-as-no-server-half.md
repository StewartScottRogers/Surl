---
id: GF-0005
title: Upstream test cases are skipped as no-server-half
area: behaviour
severity: Medium
status: open
reason:
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: no-server-half
key: behaviour:no-server-half
task: BL-3179
tasks: BL-3179
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed:
---
# GF-0005 - Upstream test cases are skipped as no-server-half

## Summary

Upstream test cases are skipped as no-server-half.

## Evidence

- win-x64, no-server-half unmeasured (commit 1ffe549f, 2026-12-03): 88 cases skipped as no-server-half.
- linux-x64, no-server-half unmeasured (commit 48cba9ef, 2026-12-04): 88 cases skipped as no-server-half.
- osx-arm64, no-server-half unmeasured (commit ef451595, 2026-12-03): 87 cases skipped as no-server-half.
- osx-x64, no-server-half unmeasured (commit af88bd80, 2026-12-26): 88 cases skipped as no-server-half.
- linux-arm64, no-server-half unmeasured (commit e8c3fc95, 2026-12-26): 88 cases skipped as no-server-half.
- win-arm64, no-server-half unmeasured (commit e8c3fc95, 2026-12-26): 88 cases skipped as no-server-half.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 no-server-half unmeasured: 88 cases skipped as no-server-half; linux-x64 no-server-half unmeasured: 88 cases skipped as no-server-half; osx-arm64 no-server-half unmeasured: 87 cases skipped as no-server-half; osx-x64 no-server-half unmeasured: 88 cases skipped as no-server-half; linux-arm64 no-server-half unmeasured: 88 cases skipped as no-server-half; win-arm64 no-server-half unmeasured: 88 cases skipped as no-server-half

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3179.
