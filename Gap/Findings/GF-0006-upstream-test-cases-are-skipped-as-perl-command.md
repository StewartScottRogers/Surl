---
id: GF-0006
title: Upstream test cases are skipped as perl-command
area: behaviour
severity: Medium
status: open
reason:
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: perl-command
key: behaviour:perl-command
task: BL-3180
tasks: BL-3180
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed:
---
# GF-0006 - Upstream test cases are skipped as perl-command

## Summary

Upstream test cases are skipped as perl-command.

## Evidence

- win-x64, perl-command unmeasured (commit 1ffe549f, 2026-12-03): 27 cases skipped as perl-command.
- linux-x64, perl-command unmeasured (commit 48cba9ef, 2026-12-04): 27 cases skipped as perl-command.
- osx-arm64, perl-command unmeasured (commit ef451595, 2026-12-03): 27 cases skipped as perl-command.
- osx-x64, perl-command unmeasured (commit af88bd80, 2026-12-26): 27 cases skipped as perl-command.
- linux-arm64, perl-command unmeasured (commit e8c3fc95, 2026-12-26): 27 cases skipped as perl-command.
- win-arm64, perl-command unmeasured (commit e8c3fc95, 2026-12-26): 27 cases skipped as perl-command.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 perl-command unmeasured: 27 cases skipped as perl-command; linux-x64 perl-command unmeasured: 27 cases skipped as perl-command; osx-arm64 perl-command unmeasured: 27 cases skipped as perl-command; osx-x64 perl-command unmeasured: 27 cases skipped as perl-command; linux-arm64 perl-command unmeasured: 27 cases skipped as perl-command; win-arm64 perl-command unmeasured: 27 cases skipped as perl-command

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3180.
