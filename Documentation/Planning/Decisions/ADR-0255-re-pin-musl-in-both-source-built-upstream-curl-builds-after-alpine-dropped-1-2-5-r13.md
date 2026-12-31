# ADR-0255 — Re-pin musl in both source-built upstream curl builds after Alpine dropped 1.2.5-r13

- **Status:** Accepted
- **Date:** 2026-12-31
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), in BL-3226.
  Stewart allowed downloading `musl` and `musl-dev` 1.2.5-r14 from Alpine through the build scripts
  on 2026-12-31. No curl binary was downloaded.
- **Amends:** [ADR-0104](ADR-0104-re-pin-the-openldap-upstream-curl-build-after-alpine-dropped-musl-dev-1-2-5-r12.md)
  decisions 1 and 2, and the SHA-256 of the `curl` and `libtests` pins made under
  [ADR-0173](ADR-0173-a-debug-upstream-curl-8-21-0-build-from-source-for-the-http-2-and-http-3-test-cases-that-need-one.md)
  and [ADR-0174](ADR-0174-how-upstream-libtest-programs-are-built-pinned-and-run-by-the-conformance-runner.md).

## Context

`Build-DebugUpstreamCurl.ps1` and `Build-OpenLdapUpstreamCurl.ps1` pinned `musl=1.2.5-r13
musl-dev=1.2.5-r13`. Alpine's v3.22 repository now serves only r14, so on 2026-12-31 `apk` refused
(`unable to select packages: musl-1.2.5-r14: breaks: world[musl=1.2.5-r13]`) and neither build could
be rebuilt once CI's cache was gone. ADR-0104's consequences foresaw this.

## Decision

1. Both scripts pin `musl=1.2.5-r14 musl-dev=1.2.5-r14`. The image digest, the other packages (all
   still served at their pinned versions), the source tarballs, the configure flags and
   `SOURCE_DATE_EPOCH` are unchanged.
2. `UpstreamCurlBuilds.json` is re-pinned (`pinned` 2026-12-31, same paths). Each build was made
   twice from clean containers on Docker Desktop (linux/amd64) with the same SHA-256 both times:
   - OpenLDAP curl: `244DE0BE1DE049E9B9A40B2F4E8E61C71040C51D1CCA5A324041062C4C898B71`
   - Debug curl: `098D65D93586BA90C33B23EBE39990DA3EBC0F3D2AD5AC45095F0AA3E20DF9A0`
   - `libtests`: `C22C66A5465A0BBC1760042CC9F293C020C830D11C90C95C7B28932AC4E54BCE`
3. Both curls report exactly the `version`, `protocols` and `features` of the old pins, so those
   fields are unchanged. The curl and library sources did not change, so no earlier measurement is
   repeated by hand; CI's conformance run uses the new binaries, and a disagreement there is a defect
   to file, not a reason to restore an old pin.

## Consequences

- The next CI run misses both caches, builds, verifies the new pins and caches them.
- Documents that record which binary an earlier run used keep the old SHA-256.
- When Alpine drops r14 the same failure returns, and the fix is again a new ADR.
