---
id: GF-0010
title: Upstream test cases are skipped as unittest
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: unittest
key: behaviour:unittest
task: BL-3184
tasks: BL-3184
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
---
# GF-0010 - Upstream test cases are skipped as unittest

## Summary

Upstream test cases are skipped as unittest.

## Evidence

- win-x64, unittest unmeasured (commit 1ffe549f, 2026-12-03): 81 cases skipped as unittest.
- linux-x64, unittest unmeasured (commit 48cba9ef, 2026-12-04): 81 cases skipped as unittest.
- osx-arm64, unittest unmeasured (commit ef451595, 2026-12-03): 81 cases skipped as unittest.
- osx-x64, unittest unmeasured (commit af88bd80, 2026-12-26): 81 cases skipped as unittest.
- linux-arm64, unittest unmeasured (commit e8c3fc95, 2026-12-26): 81 cases skipped as unittest.
- win-arm64, unittest unmeasured (commit e8c3fc95, 2026-12-26): 81 cases skipped as unittest.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 unittest unmeasured: 81 cases skipped as unittest; linux-x64 unittest unmeasured: 81 cases skipped as unittest; osx-arm64 unittest unmeasured: 81 cases skipped as unittest; osx-x64 unittest unmeasured: 81 cases skipped as unittest; linux-arm64 unittest unmeasured: 81 cases skipped as unittest; win-arm64 unittest unmeasured: 81 cases skipped as unittest
- 2026-12-31_1615: win-x64 unittest excluded: 82 cases skipped as unittest. Excluded: The cases run upstream's unit test programs, which call functions inside curl in place of the curl command, and list no server, so there is nothing for Surl to answer (ADR-0253); linux-x64 unittest excluded: 82 cases skipped as unittest. Excluded: The cases run upstream's unit test programs, which call functions inside curl in place of the curl command, and list no server, so there is nothing for Surl to answer (ADR-0253); osx-arm64 unittest excluded: 82 cases skipped as unittest. Excluded: The cases run upstream's unit test programs, which call functions inside curl in place of the curl command, and list no server, so there is nothing for Surl to answer (ADR-0253); osx-x64 unittest excluded: 82 cases skipped as unittest. Excluded: The cases run upstream's unit test programs, which call functions inside curl in place of the curl command, and list no server, so there is nothing for Surl to answer (ADR-0253); linux-arm64 unittest excluded: 82 cases skipped as unittest. Excluded: The cases run upstream's unit test programs, which call functions inside curl in place of the curl command, and list no server, so there is nothing for Surl to answer (ADR-0253); win-arm64 unittest excluded: 82 cases skipped as unittest. Excluded: The cases run upstream's unit test programs, which call functions inside curl in place of the curl command, and list no server, so there is nothing for Surl to answer (ADR-0253)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3184.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
