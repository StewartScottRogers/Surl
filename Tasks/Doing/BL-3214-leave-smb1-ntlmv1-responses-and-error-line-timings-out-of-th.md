---
id: BL-3214
title: Leave SMB1 NTLMv1 responses and error-line timings out of the Curl port comparison
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitLibrary, Conformance/Surl.Conformance.CurlPort.UnitTests, Documentation/Conformance/CurlPort]
requirement: none
created: 2026-12-31
completed:
---
# BL-3214 — Leave SMB1 NTLMv1 responses and error-line timings out of the Curl port comparison

## Goal

The Curl port comparison leaves out every value ADR-0089 decision 4 says it does, so the Phase 7 findings tables list port differences only.

## Context

Found by BL-3207. `RequestBytesNormalisation` replaces the responses of NTLMSSP messages but not the two 24-byte NTLMv1 responses of an SMB1 `SESSION_SETUP_ANDX`, so 20 SMB rows are listed on every platform (`Documentation/Conformance/CurlPort/Smb.md`). The elapsed milliseconds in curl's `after N ms` error line differ by chance (`Http3.md` finding 3, off Windows). Also decide whether surl's note of how a TLS connection ended (`Smb.md`, `Ldap.md` L-4) and the SSH teardown notes on the HTTP family (`Http.md` finding 2) stay uncompared, as an ADR-0089 amendment.

## Acceptance criteria

- [x] SMB1 NTLMv1 responses and the `after N ms` number are replaced before comparison, with unit tests.
- [ ] The rows these made listed are removed from the findings files and the README sums match.

## Notes

- Done: normalisation, unit tests, ADR-0089 Amendment 11 (TLS endings and SSH teardown stay uncompared). Coverage, complexity and CRAP: 0 failing members.
- win-x64 (port b2557fd): all 24 SMB cases agree and their rows are removed. The 4 Azure extended cases fail as before (BL-3215).
- Still to do when the curl-port-phase-7 run completes: remove the rows it shows agreeing on linux-x64 and osx-arm64 (Smb.md's two tables, Http3.md finding 3 off Windows, Ldap.md L-4 linux-x64, Http.md finding 2 osx-arm64), update those files' prose, Results tables and README.md's sums, then tick box 2.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Blocked. Waiting for run:52951870613 (curl-port-phase-7): remove the linux-x64 and osx-arm64 rows it shows agreeing
- 2026-12-31: Blocked -> Backlog. curl-port-phase-7 run 52951870613 finished; read its results and finish
- 2026-12-31: Backlog -> Doing.
