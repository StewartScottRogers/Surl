---
id: GF-0007
title: Upstream test cases are skipped as postcheck
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: postcheck
key: behaviour:postcheck
task: BL-3181
tasks: BL-3181
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
---
# GF-0007 - Upstream test cases are skipped as postcheck

## Summary

Upstream test cases are skipped as postcheck.

## Evidence

- win-x64, postcheck unmeasured (commit 1ffe549f, 2026-12-03): 6 cases skipped as postcheck.
- linux-x64, postcheck unmeasured (commit 48cba9ef, 2026-12-04): 6 cases skipped as postcheck.
- osx-arm64, postcheck unmeasured (commit ef451595, 2026-12-03): 14 cases skipped as postcheck.
- osx-x64, postcheck unmeasured (commit af88bd80, 2026-12-26): 6 cases skipped as postcheck.
- linux-arm64, postcheck unmeasured (commit e8c3fc95, 2026-12-26): 6 cases skipped as postcheck.
- win-arm64, postcheck unmeasured (commit e8c3fc95, 2026-12-26): 6 cases skipped as postcheck.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 postcheck unmeasured: 6 cases skipped as postcheck; linux-x64 postcheck unmeasured: 6 cases skipped as postcheck; osx-arm64 postcheck unmeasured: 14 cases skipped as postcheck; osx-x64 postcheck unmeasured: 6 cases skipped as postcheck; linux-arm64 postcheck unmeasured: 6 cases skipped as postcheck; win-arm64 postcheck unmeasured: 6 cases skipped as postcheck
- 2026-12-31_1615: win-x64 postcheck excluded: 6 cases skipped as postcheck. Excluded: The postcheck checks what curl --version, --manual or --help printed, and no server is run, so there is nothing for Surl to answer (ADR-0251); linux-x64 postcheck excluded: 6 cases skipped as postcheck. Excluded: The postcheck checks what curl --version, --manual or --help printed, and no server is run, so there is nothing for Surl to answer (ADR-0251); osx-arm64 postcheck excluded: 6 cases skipped as postcheck. Excluded: The postcheck checks what curl --version, --manual or --help printed, and no server is run, so there is nothing for Surl to answer (ADR-0251); osx-x64 postcheck excluded: 6 cases skipped as postcheck. Excluded: The postcheck checks what curl --version, --manual or --help printed, and no server is run, so there is nothing for Surl to answer (ADR-0251); linux-arm64 postcheck excluded: 6 cases skipped as postcheck. Excluded: The postcheck checks what curl --version, --manual or --help printed, and no server is run, so there is nothing for Surl to answer (ADR-0251); win-arm64 postcheck excluded: 6 cases skipped as postcheck. Excluded: The postcheck checks what curl --version, --manual or --help printed, and no server is run, so there is nothing for Surl to answer (ADR-0251)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3181.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
