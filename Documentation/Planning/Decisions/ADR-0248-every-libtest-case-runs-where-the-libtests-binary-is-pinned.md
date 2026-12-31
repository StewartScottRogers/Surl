# ADR-0248 — Every libtest case runs where the libtests binary is pinned; elsewhere the cases are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3178,
  for gap finding GF-0004.
- **Applies:** [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md)
  decisions 3 to 6, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md). Amends the figures of
  [ADR-0245](ADR-0245-every-debug-case-runs-with-the-debug-build-where-one-is-pinned.md) decision 2 and
  [ADR-0247](ADR-0247-a-case-the-reference-build-lacks-a-feature-for-runs-with-another-pinned-build-of-the-release.md)
  decision 4.

## Context

The gap analysis counts a test case skipped `libtest` as unmeasured. Such a case runs a program of
upstream curl's `tests/libtest`. `UpstreamCurlBuilds.json` pins those programs on `linux-x64` only
(ADR-0174). There the runner played stages 1 and 2 of ADR-0174 decision 5 (the `http` and `https`
cases), from a list of case numbers, so 116 cases stayed skipped `libtest`. Stage 3 waited for its
server halves, which are now built except RTSP's.

## Decisions

1. **Every case whose tool is a `lib` program is played where the libtests binary is pinned**,
   whatever its servers. The list of admitted numbers is removed. A case that then lacks something
   else skips for that reason (`no-server-half`, `server-not-built:rtsp` and the rest, as ADR-0174
   decision 6 says), and one that fails is counted as failed. A `tool` program is in no libtests
   binary; all of them need `unittest` and skip for that.
2. **Where no libtests binary is pinned, the gap scripts count `libtest` `excluded`**: at most 349
   on `win-x64` and 350 on `linux-arm64`, `win-arm64`, `osx-arm64` and `osx-x64`, listed in
   `Gap/Baselines/behaviour-exclusions.json`. `UpstreamTestCaseLibtestSkipCountTests` computes the
   counts from the pins and the imported cases. A larger count is unmeasured again. Building the
   programs for another platform is a new pinned build, which Stewart approves.
3. **`linux-x64` has no `libtest` exclusion.** No case there skips `libtest`. Its row (116, commit
   `48cba9ef`) predates this decision and moves only from a CI run.
4. **Two counts of earlier decisions move on `linux-x64`.** Case 558, a libtest that needs
   `TrackMemory`, now skips `debug-build` beside case 96, so that exclusion is at most 2. The
   `feature-missing` residue ADR-0247 computes there is 71, not 69, by cases 1589 and 1647; its
   exclusion is still not listed.

## Consequences

- The next `linux-x64` run plays the stage 3 cases. Those that fail are counted as failed and are
  follow-up work; none is added to the passing list unless it passes.
- Cases that move from `libtest` to another skip reason show under that reason's gap finding.
- On the five other platforms the gap score no longer counts these cases. The pass-rate rows, the
  passing lists and the pass rate are unchanged.
