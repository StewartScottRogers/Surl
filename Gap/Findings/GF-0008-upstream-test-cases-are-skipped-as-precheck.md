---
id: GF-0008
title: Upstream test cases are skipped as precheck
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: precheck
key: behaviour:precheck
task: BL-3182
tasks: BL-3182
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
---
# GF-0008 - Upstream test cases are skipped as precheck

## Summary

Upstream test cases are skipped as precheck.

## Evidence

- win-x64, precheck unmeasured (commit 1ffe549f, 2026-12-03): 6 cases skipped as precheck.
- linux-x64, precheck unmeasured (commit 48cba9ef, 2026-12-04): 7 cases skipped as precheck.
- osx-arm64, precheck unmeasured (commit ef451595, 2026-12-03): 19 cases skipped as precheck.
- osx-x64, precheck unmeasured (commit af88bd80, 2026-12-26): 6 cases skipped as precheck.
- linux-arm64, precheck unmeasured (commit e8c3fc95, 2026-12-26): 4 cases skipped as precheck.
- win-arm64, precheck unmeasured (commit e8c3fc95, 2026-12-26): 6 cases skipped as precheck.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: win-x64 precheck unmeasured: 6 cases skipped as precheck; linux-x64 precheck unmeasured: 7 cases skipped as precheck; osx-arm64 precheck unmeasured: 19 cases skipped as precheck; osx-x64 precheck unmeasured: 6 cases skipped as precheck; linux-arm64 precheck unmeasured: 4 cases skipped as precheck; win-arm64 precheck unmeasured: 6 cases skipped as precheck
- 2026-12-31_1615: win-x64 precheck excluded: 3 cases skipped as precheck. Excluded: Case 307 needs the OpenSSL engine, which no pinned build of upstream curl has, and cases 241 and 1083 need the name ip6-localhost, which the machine does not resolve (ADR-0252); linux-x64 precheck excluded: 1 cases skipped as precheck. Excluded: Case 307 needs the OpenSSL engine, which no pinned build of upstream curl has (ADR-0252); osx-arm64 precheck excluded: 3 cases skipped as precheck. Excluded: Case 307 needs the OpenSSL engine, which no pinned build of upstream curl has, and cases 241 and 1083 need the name ip6-localhost, which the machine does not resolve (ADR-0252); osx-x64 precheck excluded: 3 cases skipped as precheck. Excluded: Case 307 needs the OpenSSL engine, which no pinned build of upstream curl has, and cases 241 and 1083 need the name ip6-localhost, which the machine does not resolve (ADR-0252); linux-arm64 precheck excluded: 1 cases skipped as precheck. Excluded: Case 307 needs the OpenSSL engine, which no pinned build of upstream curl has (ADR-0252); win-arm64 precheck excluded: 3 cases skipped as precheck. Excluded: Case 307 needs the OpenSSL engine, which no pinned build of upstream curl has, and cases 241 and 1083 need the name ip6-localhost, which the machine does not resolve (ADR-0252)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3182.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
