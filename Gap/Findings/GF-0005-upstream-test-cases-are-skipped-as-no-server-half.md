---
id: GF-0005
title: Upstream test cases are skipped as no-server-half
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: win-x64, linux-x64, osx-arm64, osx-x64, linux-arm64, win-arm64
items: no-server-half
key: behaviour:no-server-half
task: BL-3179
tasks: BL-3179
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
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
- 2026-12-31_1615: win-x64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); linux-x64 no-server-half excluded: 125 cases skipped as no-server-half. Excluded: As on the other platforms, with the libtest cases that list no server, which the pinned libtests binary reaches here, and the TrackMemory cases 96 and 558, which the pinned Debug build reaches here (ADR-0245, ADR-0248, ADR-0249); osx-arm64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); osx-x64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); linux-arm64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); win-arm64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249)
- 2027-01-01_0428: win-x64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); linux-x64 no-server-half excluded: 127 cases skipped as no-server-half. Excluded: As on the other platforms, with the libtest cases that list no server, which the pinned libtests binary reaches here, and the TrackMemory cases 96 and 558, which the pinned Debug build reaches here (ADR-0245, ADR-0248, ADR-0249); osx-arm64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); osx-x64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); linux-arm64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249); win-arm64 no-server-half excluded: 91 cases skipped as no-server-half. Excluded: The cases list no server but file or none, so upstream runs no server and there is nothing for Surl to answer (ADR-0249)

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3179.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
