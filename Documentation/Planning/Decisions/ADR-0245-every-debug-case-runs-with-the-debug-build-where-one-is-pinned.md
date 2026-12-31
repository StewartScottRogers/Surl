# ADR-0245 — Every Debug case runs with the Debug build where one is pinned; the rest are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3175,
  for gap finding GF-0001.
- **Applies:** [ADR-0173](ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md)
  decisions 4 and 6, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

The gap analysis counts a test case skipped `debug-build` as unmeasured. Such a case lists `Debug`
or `TrackMemory` in its `<features>`, which only an `--enable-debug` or memory-tracking build of
upstream curl has. `UpstreamCurlBuilds.json` pins one Debug build, on `linux-x64` (ADR-0173). The
conformance run played only six cases with it (358, 359, 2400, 2401, 2406, 2501), so 44 cases
stayed skipped `debug-build` there although a pinned build could play them. No pinned build lists
`TrackMemory`. `win-x64`, `linux-arm64`, `win-arm64`, `osx-arm64` and `osx-x64` pin no Debug build.

## Decisions

1. **Every case listing `Debug` is selected under, and played with, the pinned Debug build** where
   the platform has one, as ADR-0173 decisions 4 and 6 say. A libtest case admitted by ADR-0174
   keeps its libtests binary. A case that then lacks something else skips for that reason, and one
   that fails is counted as failed. The hard-coded list of six numbers is removed.
2. **Where no pinned build can play them, the gap scripts count them `excluded`.**
   `Gap/Baselines/behaviour-exclusions.json` lists the skip reason, the platforms and why.
   `Write-GapFindings.ps1` and `Export-GapDashboardData.ps1` read it.
   - `win-x64`, `linux-arm64`, `win-arm64`, `osx-arm64`, `osx-x64`: all of `debug-build`.
   - `linux-x64`: `debug-build` only while it counts at most 1, which is case 96
     (`TrackMemory`, `curl --version`). The other two `TrackMemory` cases, 558 and 1330, skip
     `libtest` and `unittest`. A larger count, such as the 44 of a row measured before this
     decision, stays unmeasured.
3. **The exclusion is a limit of the pins, not of Surl.** It ends for a platform when a Debug build
   is pinned for it, which is a download Stewart approves (ADR-0173 found no reproducible route for
   Windows or macOS). Nothing about what a case checks is changed, and no pass-rate figure is edited.

## Consequences

- The pass-rate rows keep their `debug-build` counts, and the pass rate is unchanged: both still
  state what was skipped.
- The `linux-x64` row and passing list move only from a CI run made after this change.
- On the five other platforms the gap score no longer counts these cases.
