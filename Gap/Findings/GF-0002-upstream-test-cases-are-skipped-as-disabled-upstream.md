---
id: GF-0002
title: Upstream test cases are skipped as disabled-upstream
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: disabled-upstream
key: behaviour:disabled-upstream
task: BL-3176
tasks: BL-3176
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
---
# GF-0002 - Upstream test cases are skipped as disabled-upstream

## Summary

Upstream test cases are skipped as disabled-upstream.

## Evidence

- win-x64, disabled-upstream unmeasured (commit 1ffe549f, 2026-12-03): 19 cases skipped as disabled-upstream.
- linux-x64, disabled-upstream unmeasured (commit 48cba9ef, 2026-12-04): 14 cases skipped as disabled-upstream.
- osx-arm64, disabled-upstream unmeasured (commit ef451595, 2026-12-03): 14 cases skipped as disabled-upstream.
- osx-x64, disabled-upstream unmeasured (commit af88bd80, 2026-12-26): 14 cases skipped as disabled-upstream.
- linux-arm64, disabled-upstream unmeasured (commit e8c3fc95, 2026-12-26): 14 cases skipped as disabled-upstream.
- win-arm64, disabled-upstream unmeasured (commit e8c3fc95, 2026-12-26): 14 cases skipped as disabled-upstream.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 disabled-upstream unmeasured: 19 cases skipped as disabled-upstream; linux-x64 disabled-upstream unmeasured: 14 cases skipped as disabled-upstream; osx-arm64 disabled-upstream unmeasured: 14 cases skipped as disabled-upstream; osx-x64 disabled-upstream unmeasured: 14 cases skipped as disabled-upstream; linux-arm64 disabled-upstream unmeasured: 14 cases skipped as disabled-upstream; win-arm64 disabled-upstream unmeasured: 14 cases skipped as disabled-upstream
- 2026-12-31_1615: win-x64 disabled-upstream excluded: 19 cases skipped as disabled-upstream. Excluded: Upstream's tests/data/DISABLED lists the cases, so upstream takes no verdict from them (ADR-0246); linux-x64 disabled-upstream excluded: 14 cases skipped as disabled-upstream. Excluded: Upstream's tests/data/DISABLED lists the cases, so upstream takes no verdict from them (ADR-0246); osx-arm64 disabled-upstream excluded: 14 cases skipped as disabled-upstream. Excluded: Upstream's tests/data/DISABLED lists the cases, so upstream takes no verdict from them (ADR-0246); osx-x64 disabled-upstream excluded: 14 cases skipped as disabled-upstream. Excluded: Upstream's tests/data/DISABLED lists the cases, so upstream takes no verdict from them (ADR-0246); linux-arm64 disabled-upstream excluded: 14 cases skipped as disabled-upstream. Excluded: Upstream's tests/data/DISABLED lists the cases, so upstream takes no verdict from them (ADR-0246); win-arm64 disabled-upstream excluded: 14 cases skipped as disabled-upstream. Excluded: Upstream's tests/data/DISABLED lists the cases, so upstream takes no verdict from them (ADR-0246)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3176.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
