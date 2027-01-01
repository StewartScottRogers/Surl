---
id: GF-0013
title: The linux-x64 libtests binary is built without libssh2, so SFTP libtest cases 582 and 583 cannot run
area: behaviour
severity: Low
status: closed
reason: Run 2027-01-01_0428 measured every item match or excluded.
platforms: linux-x64
items: protocol-missing:<name>
key: behaviour:the-linux-x64-libtests-binary-is-built-without-libssh2-so-sf
task: BL-3225
tasks: BL-3225
found: 2026-12-31
found-at: 104768ca7e4f06bf6562af59fb239a4dda927faf
regression: false
closed: 2027-01-01
---
# GF-0013 - The linux-x64 libtests binary is built without libssh2, so SFTP libtest cases 582 and 583 cannot run

## Summary

The linux-x64 libtests binary is built without libssh2, so SFTP libtest cases 582 and 583 cannot run.

## Evidence

- linux-x64, protocol-missing:<name> unmeasured (commit 1bff7638, 2026-12-31): 2 cases skipped as protocol-missing:<name>.

> Cases test582 and test583 (<server> sftp, <tool> lib%TESTNUMBER) in Conformance/Surl.Conformance.UnitTests/UpstreamTestCases/data/ are the only cases with a <tool> that name sftp or scp; no file records a reason per case, so they were chosen that way, and the count matches the 2 in Documentation/Conformance/Upstream-Test-Case-Pass-Rate.md lines 105 and 320. Neither is in any upstream-test-cases-passing list. Libtest cases are selected with the Debug build's report (UpstreamTestCasesAgainstSurlTests.cs, LibtestClientFor, lines 469-492). UpstreamCurlBuilds.json lines 73-81: the linux-x64 Debug build's protocols have no scp or sftp; lines 83-93: the libtests program is built beside it against its static libcurl. Build-DebugUpstreamCurl.ps1 line 117 configures --without-libssh2. UpstreamTestCaseSelector.FindProtocolMissing (lines 104-109) therefore returns protocol-missing:sftp. The linux-x64 reference build (lines 51-59) has sftp but does not run libtest programs. Not checked: nothing was built or run, so whether 582 and 583 pass against Surl with an SSH-capable libtests is unknown.

## Suggestion

> Change Build-DebugUpstreamCurl.ps1 to add a libssh2 source tarball pinned by SHA-256 (1.11.1, the version the reference build reports), build it static with the OpenSSL backend, and configure curl with --with-libssh2=/build/prefix instead of --without-libssh2. Rebuild with -CompareTwoBuilds, then update the linux-x64 Debug curl's sha256, version and protocols and the libtests program hash in UpstreamCurlBuilds.json. Record it in an ADR amending ADR-0173 and ADR-0174. The CI cache key in .github/actions/upstream-curl/action.yml already includes the pin hash and the script hash. After a CI run, add 582 and 583 (if they pass) to upstream-test-cases-passing.linux-x64.txt beside the pass-rate file and update Upstream-Test-Case-Pass-Rate.md. The new Debug binary also runs the Debug-listing cases, so check that they still pass. Touches: Build-DebugUpstreamCurl.ps1, UpstreamCurlBuilds.json, Documentation/Planning/Decisions, Documentation/Conformance, Conformance/Surl.Conformance.UnitTests/UpstreamTestCases.

## Measurements

- 2026-12-31_1615: linux-x64 protocol-missing:<name> unmeasured: 2 cases skipped as protocol-missing:<name>
- 2027-01-01_0428: linux-x64 protocol-missing:<name> match: 0 cases skipped as protocol-missing:<name>

## Log

- 2026-12-31: filed open by run 2026-12-31_1615.
- 2026-12-31: Filed BL-3225.
- 2027-01-01: open -> closed. Run 2027-01-01_0428 measured every item match or excluded.
