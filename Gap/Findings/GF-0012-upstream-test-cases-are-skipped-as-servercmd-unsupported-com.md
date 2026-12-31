---
id: GF-0012
title: Upstream test cases are skipped as servercmd-unsupported:<command>
area: behaviour
severity: Medium
status: closed
reason: Run 2026-12-31_1615 measured every item match or excluded.
platforms: linux-x64
items: servercmd-unsupported:<command>
key: behaviour:servercmd-unsupported-command
task: BL-3186
tasks: BL-3186
found: 2026-12-30
found-at: a5d97d56d6078fa0eff8114dc95e3985e11677fb
regression: false
closed: 2026-12-31
---
# GF-0012 - Upstream test cases are skipped as servercmd-unsupported:<command>

## Summary

Upstream test cases are skipped as servercmd-unsupported:<command>.

## Evidence

- linux-x64, servercmd-unsupported:<command> unmeasured (commit 48cba9ef, 2026-12-04): 27 cases skipped as servercmd-unsupported:<command>.

## Suggestion

Make these cases run and pass, then update the pass-rate rows.

## Measurements

- 2026-12-30_2240: linux-x64 servercmd-unsupported:<command> unmeasured: 27 cases skipped as servercmd-unsupported:<command>
- 2026-12-31_1615: linux-x64 servercmd-unsupported:<command> match: 0 cases skipped as servercmd-unsupported:<command>

## Log

- 2026-12-30: filed open by run 2026-12-30_2240.
- 2026-12-30: Filed BL-3186.
- 2026-12-31: open -> closed. Run 2026-12-31_1615 measured every item match or excluded.
