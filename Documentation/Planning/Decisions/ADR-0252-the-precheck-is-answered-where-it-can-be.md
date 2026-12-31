# ADR-0252 — A test case's precheck is answered where it can be, and the three it cannot be are excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3182,
  for gap finding GF-0008.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  (with its amendment of BL-2340; amends the order of its decision 3),
  [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md), [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md).

## Context

A case is skipped `precheck` when the selector does not recognise its `<precheck>`, and
`precheck:<output>` when a recognised one fails as the case runs. The pass-rate page counts both as
`precheck`. At tag `curl-8_21_0` they are:

| Case | Precheck | Skipped on |
| --- | --- | --- |
| 518, 537, 678, 1960 | `%LIBTESTS lib%TESTNUMBER check` | `linux-x64`, the one platform with libtests pinned |
| 1085 | `%RESOLVE --ipv6 ::1` | every platform; it lists no server |
| 1291 | a Perl line writing a config file | every platform; it lists no server |
| 2072 | a Perl line asking for a Unix system | every platform; its only server is `file` |
| 307 | `test307.pl`, which asks curl for the OpenSSL engine | every platform |
| 241, 1083 | `%RESOLVE --ipv6 ip6-localhost`, played since BL-2342 | `win-x64`, `win-arm64`, `osx-arm64`, `osx-x64`, where the name does not resolve |

## Decisions

1. **The runner answers the libtest checks.** For a case whose precheck is
   `%LIBTESTS lib%TESTNUMBER check` and whose tool is that program, the pinned `libtests` binary is
   run as `lib<N> check` before the case, and read as runtests reads a precheck command: output on
   stdout skips the case with its first line, a non-zero exit skips it `precheck command error`, and
   otherwise the case runs.
2. **A case with no server half skips `no-server-half` whatever its precheck asks.** The selector
   asks about an unrecognised precheck after the server half, not before. Cases 1085, 1291 and 2072
   give Surl nothing to answer (ADR-0249), so writing their checks in C# would play nothing. The
   `no-server-half` bound of the gap scripts rises by these three, to 91, and 125 on `linux-x64`.
3. **Case 307 stays skipped.** Its command is `--engine openssl`. Both pinned `win-x64` `curl`
   builds answer `--engine list` with `<none>`, and the OpenSSL one (`589C8E4D…`) fails
   `--engine openssl` with exit 53 before it connects. The reference builds of the other platforms
   are the same stunnel/static-curl release built against OpenSSL 4.0.1, which has no engines; they
   were not run for this decision. Answering the precheck could only skip the case.
4. **Cases 241 and 1083 stay skipped where `ip6-localhost` does not resolve.** curl itself has to
   resolve the name in the case's URL. The runner cannot make it do so without editing the
   machine's hosts file or adding `--resolve` to the case's command, which would be another test.
5. **The gap scripts count `precheck` `excluded`**: at most 3 on `win-x64`, `win-arm64`,
   `osx-arm64` and `osx-x64` (307, 241, 1083), and at most 1 on `linux-x64` and `linux-arm64` (307).
6. **A larger count is unmeasured again.** `UpstreamTestCasePrecheckSkipCountTests` computes the
   selector's skips from the pins and the imported cases and fails when a case other than 307 is
   among them.

## Consequences

- Cases 518, 537, 678 and 1960 run on `linux-x64` from its next run; whether they pass is what that
  run says.
- `win-x64` runs no case it did not run before: three cases move from `precheck` to
  `no-server-half`.
- A platform's `precheck` row stays unmeasured in the gap score until the row is re-measured, since
  its old count is above the bound.
