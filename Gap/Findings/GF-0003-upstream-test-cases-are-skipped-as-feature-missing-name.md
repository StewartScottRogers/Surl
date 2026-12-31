---
id: GF-0003
title: Upstream test cases are skipped as feature-missing:<name>
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: feature-missing:<name>
key: behaviour:feature-missing-name
task: BL-3177
tasks: BL-3177
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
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
- 2026-12-31_1615: win-x64 feature-missing:<name> excluded: 116 cases skipped as feature-missing:<name>. Excluded: No pinned Windows build of upstream curl can run the cases: they rule out SSPI, win32 or IDN or IPv6, or need GSS-API or override-dns (ADR-0247); linux-x64 feature-missing:<name> excluded: 71 cases skipped as feature-missing:<name>. Excluded: No pinned build of upstream curl for linux-x64 can run the cases: each needs or rules out a feature the build it is selected under lacks or has (ADR-0247, ADR-0248); osx-arm64 feature-missing:<name> excluded: 16 cases skipped as feature-missing:<name>. Excluded: No pinned build of upstream curl for the platform can run the cases: each needs or rules out a feature its one pin lacks or has (ADR-0247); osx-x64 feature-missing:<name> excluded: 16 cases skipped as feature-missing:<name>. Excluded: No pinned build of upstream curl for the platform can run the cases: each needs or rules out a feature its one pin lacks or has (ADR-0247); linux-arm64 feature-missing:<name> excluded: 16 cases skipped as feature-missing:<name>. Excluded: No pinned build of upstream curl for the platform can run the cases: each needs or rules out a feature its one pin lacks or has (ADR-0247); win-arm64 feature-missing:<name> excluded: 127 cases skipped as feature-missing:<name>. Excluded: No pinned build of upstream curl for win-arm64 can run the cases: each needs or rules out a feature its one pin lacks or has (ADR-0247)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3177.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
