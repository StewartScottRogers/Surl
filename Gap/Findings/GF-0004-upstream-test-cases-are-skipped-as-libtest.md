---
id: GF-0004
title: Upstream test cases are skipped as libtest
area: behaviour
severity: Medium
status: open
reason:
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: libtest
key: behaviour:libtest
task: BL-3178
tasks: BL-3178
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed:
---
# GF-0004 - Upstream test cases are skipped as libtest

## Summary

Upstream test cases are skipped as libtest.

## Evidence

- win-x64, libtest unmeasured (commit 1ffe549f, 2026-12-03): 349 cases skipped as libtest.
- linux-x64, libtest unmeasured (commit 48cba9ef, 2026-12-04): 116 cases skipped as libtest.
- osx-arm64, libtest unmeasured (commit ef451595, 2026-12-03): 350 cases skipped as libtest.
- osx-x64, libtest unmeasured (commit af88bd80, 2026-12-26): 350 cases skipped as libtest.
- linux-arm64, libtest unmeasured (commit e8c3fc95, 2026-12-26): 350 cases skipped as libtest.
- win-arm64, libtest unmeasured (commit e8c3fc95, 2026-12-26): 350 cases skipped as libtest.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 libtest unmeasured: 349 cases skipped as libtest; linux-x64 libtest unmeasured: 116 cases skipped as libtest; osx-arm64 libtest unmeasured: 350 cases skipped as libtest; osx-x64 libtest unmeasured: 350 cases skipped as libtest; linux-arm64 libtest unmeasured: 350 cases skipped as libtest; win-arm64 libtest unmeasured: 350 cases skipped as libtest

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3178.
