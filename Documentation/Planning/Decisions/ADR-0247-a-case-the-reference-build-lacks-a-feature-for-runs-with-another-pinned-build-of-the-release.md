# ADR-0247 — A case the reference build skips as feature-missing runs with another pinned build of the release; what no pin can run is excluded from the gap score

- **Status:** Accepted
- **Date:** 2026-12-30
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3177,
  for gap finding GF-0003.
- **Applies:** [ADR-0080](ADR-0080-how-surl-plays-the-server-half-of-upstream-curls-test-cases.md)
  decision 3, [ADR-0243](ADR-0243-surls-audit-and-gap-offices.md),
  [ADR-0245](ADR-0245-every-debug-case-runs-with-the-debug-build-where-one-is-pinned.md).

## Context

A test case is skipped `feature-missing:<name>` when the client it is selected under lacks a feature
the case requires, or has one it rules out with `!`. The conformance run selected every case that is
not an `smb`, `Debug` or libtest case under the platform's reference build only, although
`UpstreamCurlBuilds.json` pins other builds of the same release that differ: the static OpenSSL build
on `win-x64` (HTTP/2, HTTP/3, TLS-SRP, ECH, SSLS-EXPORT, no Schannel) and the OpenLDAP build on
`linux-x64` (GSS-API, no IDN). The pins' own comment says a reference build is used "unless a case
needs what it lacks".

## Decisions

1. **A case the reference build skips as `feature-missing:` is played with the first other pinned
   build of the platform that runs it**: a supplementary curl of the reference build's `libcurl`
   release that is not a Debug build. This widens what ADR-0017, ADR-0030, ADR-0076, ADR-0081 and
   ADR-0082 use those builds for. The 8.22.0 comparison build is another release and is never used;
   a case listing `Debug` and a libtest case keep the clients ADR-0173 and ADR-0174 give them.
2. **A run that lacks a pinned other build tolerates the `feature-missing` skip of a listed case**,
   as it does for the Debug build. With every pinned build present, nothing is tolerated.
3. **What no pinned build can run is counted `excluded` by the gap scripts**, up to the count that
   `UpstreamTestCaseFeatureMissingResidueTests` computes from the pins and the imported cases
   (`Gap/Baselines/behaviour-exclusions.json`). A larger count, such as `win-x64`'s 143 from before
   this decision, stays unmeasured.

| Missing | Why no pinned build can run the case | Cases |
| --- | --- | --- |
| `!SSPI` | every Windows build has SSPI | 86 on Windows |
| `!win32` | every Windows build is a win32 build | 21 on Windows |
| `codeset-utf8` | derived only off Windows | 4 on `win-arm64` |
| `!IDN` | the cases also rule out win32; only `linux-x64` pins a build without IDN | 959-961, except on `linux-x64` |
| `!IPv6` | every pin has IPv6 | 1454 |
| `override-dns` | needs a memory-debug build over c-ares (`src/curlinfo.c`); the Debug build has no c-ares | 2102-2104 |
| `GSS-API` | only the `linux-x64` OpenLDAP build has it, and it is not a Debug build | 2077, 2078 except on `linux-x64`; 1582, 2056, 2057 on `linux-x64` |
| `Schannel` | only the Windows reference and 8.22.0 comparison builds have Schannel | 6 off `win-x64` |
| `ldap` | case 445 also needs `scp` and `sftp`, which the OpenLDAP build lacks | off `win-x64` |
| `NTLM`, `crypto`, `Unicode`, `!threaded-resolver` | `Debug` and libtest cases, and the Debug build lacks these | 55 on `linux-x64` |

4. **The `linux-x64` exclusion is not listed yet.** Its row (59, commit `48cba9ef`) predates this
   decision and counts cases that now run, so any limit of 59 or more would exclude them unmeasured.
   It is added, at 69, when a CI run has moved the row. Added on 2026-12-30 at 71 (ADR-0248
   decision 4), with the row of CI run 52884560699.

The exclusions are a limit of the pins, not of Surl. They end for a platform when a build that has
the feature is pinned for it, which is a download Stewart approves.

## Consequences

- On `win-x64` 27 more cases are played (ECH, OpenSSL, TLS-SRP, `h2c`, `http/2`, `http/3`,
  `ssl-sessions`, `!Schannel`); on `linux-x64` the `!IDN` and `GSS-API` cases the OpenLDAP build can
  run. No check of any case changes.
- CI's Linux `Upstream test cases` job builds the OpenLDAP build too.
