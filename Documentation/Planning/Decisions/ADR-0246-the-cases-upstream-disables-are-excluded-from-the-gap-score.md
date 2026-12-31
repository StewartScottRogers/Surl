# ADR-0246 — The test cases upstream disables are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3176,
  for gap finding GF-0002.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  decision 3, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

A case listed in upstream's `tests/data/DISABLED` is skipped `disabled-upstream` (ADR-0080), and
the gap analysis counted it as unmeasured. The file's own header says it lists the cases "that
should not run when all test cases are run by runtests.pl". Upstream curl is Surl's only oracle,
and upstream takes no verdict from these cases.

The list holds 14 cases on every platform at tag `curl-8_21_0`, and 5 more under `%if` lines for
the reference build on `win-x64` (165, 1448, 1560, 2046 and 2047).

Measured on `win-x64` with the pinned reference build at the tree of this decision, by playing
those 19 cases once with the list ignored (a temporary local change, not committed):

| Cases | Result without the list |
| --- | --- |
| 165, 323, 594, 1182, 1209, 1307, 1448, 1512, 1560, 1801, 2043, 2046, 2047 | skipped for another reason (`feature-missing`, `libtest`, `perl-command`, `no-server-half`, `servercmd-unsupported:NODATACONN`, `unittest`) |
| 836, 882, 938 | failed: the case expects the first connection's goodbye before the second connection's first command, and curl 8.21.0 sends the second connection's command first |
| 1211 | failed: the case expects no `QUIT`, and curl 8.21.0 sends one |
| 1184, 1316 | passed |

The four failures are differences between the case's expectation and what the pinned curl sends,
not bytes Surl chooses. Upstream's comments give flakiness in CI for 1184 and 1801.

## Decisions

1. **The skip stays.** Surl runs what upstream runs. The two cases that passed are not added to any
   pass rate or passing list.
2. **The gap scripts count `disabled-upstream` `excluded` on every platform**, listed in
   `Gap/Baselines/behaviour-exclusions.json`: at most 19 on `win-x64` and 14 elsewhere.
3. **A larger count is unmeasured again.** A new pinned tag or build that disables more cases shows
   as a gap until this decision is read against the new list.

## Consequences

- The pass-rate rows, the passing lists and the selection rules are unchanged.
- The gap score no longer counts these cases.
