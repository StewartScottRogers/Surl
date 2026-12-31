# ADR-0245 — Every Debug case runs with the Debug build where one is pinned; the rest are excluded from the gap score

- **Status:** Accepted; its statements on `TrackMemory` and the `linux-x64` exclusion are replaced by
  [amendment 1](#amendment-1-2026-12-31-bl-3192-the-debug-build-has-trackmemory), whose decision 4 is
  replaced by [amendment 2](#amendment-2-2026-12-31-bl-3217-the-runner-makes-runtests-memory-check)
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

## Amendment 1 (2026-12-31, BL-3192): the Debug build has TrackMemory

Decided by Claude under Stewart's delegation.

`checksystemfeatures` in `tests/runtests.pl` at tag `curl-8_21_0` sets both `Debug` and
`TrackMemory` from `$feat =~ /\bDebug/`, so the pinned Debug build has `TrackMemory`. Measured with
that build (SHA-256 `0B847174...04AA`, run in Linux): `CURL_MEMDEBUG=<file> curl --version` writes
the memory dump, with `MEM tool_cfgable.c` lines. The statements above that no pinned build lists
or has `TrackMemory` were wrong about what the build has.

1. `UpstreamCurlBuildFeatures` gives `Debug` and `TrackMemory` to a build whose features list
   `Debug`; a `TrackMemory` word alone gives neither, as in runtests.
2. A case listing `TrackMemory` is selected under the pinned Debug build, like one listing `Debug`.
3. Cases 96 (`curl --version`) and 558 (`lib558`) name no server, so on `linux-x64` they skip
   `no-server-half` (ADR-0249). Case 1330 still skips `unittest`. No `linux-x64` case skips
   `debug-build`, so its `debug-build` exclusion is removed and its `no-server-half` limit rises from
   125 to 127. A row measured before this amendment counts the two as `debug-build`, unmeasured,
   until a CI run measures it again.
4. No case listing `TrackMemory` is played, so the runner does not set `CURL_MEMDEBUG`. Runtests,
   with `TrackMemory`, also fails any case whose curl leaks memory; Surl's runner does not make that
   check on the cases it plays with the Debug build.

## Amendment 2 (2026-12-31, BL-3217): the runner makes runtests' memory check

Decided by Claude under Stewart's delegation. It replaces decision 4 of amendment 1.

A case passes only as runtests would judge it, and with `TrackMemory` that includes the memory dump.
A failure there is a fault of curl or of what the replies make curl do, not by itself a Surl defect, but
leaving the check out would count as passed a case upstream counts as failed.

1. As `runner.pm`, the runner sets `CURL_MEMDEBUG` to `%LOGDIR/memdump` for every case, except a command
   whose `option` says `no-memdebug`.
2. As `singletest_check` in `runtests.pl`, after the exit code and for a client with `TrackMemory`: whatever
   `memanalyzer.pm` reports (leaked memory, descriptors, files or address lists, or an unmatched or unreadable
   line) fails the case `memory`; more allocations than `<verify><limits>` allows (else 1000) fails it
   `allocs`; more bytes at once (else 1000000) fails it `allocsize`. A missing dump fails nothing.
3. Torture tests and valgrind, which runtests runs only when asked, stay out.
