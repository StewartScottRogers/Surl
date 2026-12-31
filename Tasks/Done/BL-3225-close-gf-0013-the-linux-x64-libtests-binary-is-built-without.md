---
id: BL-3225
title: Close GF-0013: The linux-x64 libtests binary is built without libssh2, so SFTP libtest cases 582 and 583 cannot run
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Build-DebugUpstreamCurl.ps1, UpstreamCurlBuilds.json, Documentation/Planning/Decisions, Documentation/Conformance, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3225 — Close GF-0013: The linux-x64 libtests binary is built without libssh2, so SFTP libtest cases 582 and 583 cannot run

## Goal

Gap finding GF-0013 is closed: a later gap analysis measures `protocol-missing:<name>` as `match`, or `excluded` with a reason, on linux-x64.

## Context

- Finding: GF-0013, `Gap/Findings/GF-0013-the-linux-x64-libtests-binary-is-built-without-libssh2-so-sf.md`, filed by the gap analysis office (ADR-0243).
- Area: behaviour. Severity: Low.
- Platforms: linux-x64. Lanes test only on Windows, so another platform's proof is a CI run on it.
- Items: `protocol-missing:<name>`.
- Touches: the Debug build's script and pins, the ADRs, the pass-rate documents and the passing list.
- What is measured, and how, is in `Gap/README.md`. The finding closes only when a later measurement says so (`Gap/Triage.md`), never because this task reaches Done.

Evidence, copied from the finding:

- linux-x64, protocol-missing:<name> unmeasured (commit 1bff7638, 2026-12-31): 2 cases skipped as protocol-missing:<name>.

> Cases test582 and test583 (<server> sftp, <tool> lib%TESTNUMBER) in Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/ are the only cases with a <tool> that name sftp or scp; no file records a reason per case, so they were chosen that way, and the count matches the 2 in Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md lines 105 and 320. Neither is in any upstream-test-cases-passing list. Libtest cases are selected with the Debug build's report (UpstreamTestCasesAgainstSurlTests.cs, LibtestClientFor, lines 469-492). UpstreamCurlBuilds.json lines 73-81: the linux-x64 Debug build's protocols have no scp or sftp; lines 83-93: the libtests program is built beside it against its static libcurl. Build-DebugUpstreamCurl.ps1 line 117 configures --without-libssh2. UpstreamTestCaseSelector.FindProtocolMissing (lines 104-109) therefore returns protocol-missing:sftp. The linux-x64 reference build (lines 51-59) has sftp but does not run libtest programs. Not checked: nothing was built or run, so whether 582 and 583 pass against Surl with an SSH-capable libtests is unknown.

Suggestion, copied from the finding:

> Change Build-DebugUpstreamCurl.ps1 to add a libssh2 source tarball pinned by SHA-256 (1.11.1, the version the reference build reports), build it static with the OpenSSL backend, and configure curl with --with-libssh2=/build/prefix instead of --without-libssh2. Rebuild with -CompareTwoBuilds, then update the linux-x64 Debug curl's sha256, version and protocols and the libtests program hash in UpstreamCurlBuilds.json. Record it in an ADR amending ADR-0173 and ADR-0174. The CI cache key in .github/actions/upstream-curl/action.yml already includes the pin hash and the script hash. After a CI run, add 582 and 583 (if they pass) to upstream-test-cases-passing.linux-x64.txt beside the pass-rate file and update Upstream-Test-Case-Pass-Rate.md. The new Debug binary also runs the Debug-listing cases, so check that they still pass. Touches: Build-DebugUpstreamCurl.ps1, UpstreamCurlBuilds.json, Documentation/Planning/Decisions, Documentation/Conformance, Conformance/Surl.Conformance.UnitTests/UpstreamTestCases.

## Acceptance criteria

- [x] `protocol-missing:<name>` measures `match` on linux-x64, or is `excluded` with a reason recorded in an ADR.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) pass.

## Notes

**2026-12-31, second lane.** BL-3226 re-pinned musl. The script change below is made and pushed (d6a9b993fc), built twice
with the same hashes, pinned in `UpstreamCurlBuilds.json` and recorded in ADR-0256; `curl -V` lists scp and sftp.
After run 53013578159: read the ubuntu-latest "Upstream test cases" artifact; if 582 and 583 pass, add them to
`Documentation/Conformance/upstream-test-cases-passing.linux-x64.txt`, raise the linux-x64 counts in
`Upstream-Test-Case-Pass-Rate.md` and check no listed case regressed. The gap measurement closes the finding.

The earlier note, from before the re-pin:

Tried 2026-12-31. Nothing but this file changed: no script, pin, ADR or result.

**What stops it.** `Build-DebugUpstreamCurl.ps1` pins `musl=1.2.5-r13 musl-dev=1.2.5-r13`, and Alpine now serves only
`r14`: `apk` in the local Docker run answered `unable to select packages: musl-1.2.5-r14: breaks: world[musl=1.2.5-r13]`
and nothing was compiled. The fix is the kind ADR-0104 records (pin `musl=1.2.5-r14 musl-dev=1.2.5-r14`), but it
downloads a package revision, and the lane that tried was told to download none. Any change to the script changes CI's
cache key, so CI would rebuild and fail the same way; the script was therefore left unchanged.

**The same pin is in the other build.** `Build-OpenLdapUpstreamCurl.ps1` also pins `r13`, and by the same rule neither
build can be rebuilt on a cache miss until both are re-pinned.

**libssh2, ready to use.** `libssh2-1.11.1.tar.xz` from `https://libssh2.org/download/libssh2-1.11.1.tar.xz`,
721700 bytes, SHA-256 `9954CB54C4F548198A7CBEBAD248BDC87DD64BD26185708A294B2B50771E3769`, downloaded 2026-12-31.

**Script change, written and not yet run through** (ADR number 0255 was free when tried):
- add that tarball to `$sources` and `tar -xJf` it with the others;
- after OpenSSL's `make -s install_sw`, in `/build/libssh2-1.11.1`: `./configure -q --prefix=/build/prefix
  --disable-shared --enable-static --disable-examples-build --disable-docker-tests --disable-sshd-tests
  --with-crypto=openssl --with-libssl-prefix=/build/prefix --without-libz`, `make`, `make install`;
- configure curl with `--with-libssh2=/build/prefix` in place of `--without-libssh2`;
- name libssh2, SCP and SFTP in the script's help, and six source tarballs where it says five.

Then build with `-CompareTwoBuilds`, update both linux-x64 pins, record the ADR and take the verdicts from CI.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Alpine no longer serves the pinned musl 1.2.5-r13, so the Debug curl cannot be rebuilt without downloading musl 1.2.5-r14, which the lane's brief did not allow; the coordinator can clear it by allowing that re-pin, as in ADR-0104 (see Notes)
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Blocked. Waiting for run:53013578159 (ci)
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. 582 and 583 pass on linux-x64 with libssh2 in the Debug build (CI run 53013578159)
