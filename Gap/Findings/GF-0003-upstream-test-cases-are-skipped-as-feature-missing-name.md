---
id: GF-0003
title: Upstream test cases are skipped as feature-missing:<name>
area: behaviour
severity: Medium
status: open
reason:
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: feature-missing:<name>
key: behaviour:feature-missing-name
task: BL-3177
tasks: BL-3177
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed:
---
# GF-0003 - Upstream test cases are skipped as feature-missing:<name>

## Summary

Upstream test cases are skipped as feature-missing:<name>.

## Evidence

- win-x64, feature-missing:<name> unmeasured (commit 1ffe549f, 2026-12-03): 143 cases skipped as feature-missing:<name>.
- linux-x64, feature-missing:<name> unmeasured (commit 48cba9ef, 2026-12-04): 59 cases skipped as feature-missing:<name>.
- osx-arm64, feature-missing:<name> unmeasured (commit ef451595, 2026-12-03): 16 cases skipped as feature-missing:<name>.
- osx-x64, feature-missing:<name> unmeasured (commit af88bd80, 2026-12-26): 16 cases skipped as feature-missing:<name>.
- linux-arm64, feature-missing:<name> unmeasured (commit e8c3fc95, 2026-12-26): 16 cases skipped as feature-missing:<name>.
- win-arm64, feature-missing:<name> unmeasured (commit e8c3fc95, 2026-12-26): 127 cases skipped as feature-missing:<name>.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 feature-missing:<name> unmeasured: 143 cases skipped as feature-missing:<name>; linux-x64 feature-missing:<name> unmeasured: 59 cases skipped as feature-missing:<name>; osx-arm64 feature-missing:<name> unmeasured: 16 cases skipped as feature-missing:<name>; osx-x64 feature-missing:<name> unmeasured: 16 cases skipped as feature-missing:<name>; linux-arm64 feature-missing:<name> unmeasured: 16 cases skipped as feature-missing:<name>; win-arm64 feature-missing:<name> unmeasured: 127 cases skipped as feature-missing:<name>

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3177.
