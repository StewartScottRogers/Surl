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

- [ ] SMB1 NTLMv1 responses and the `after N ms` number are replaced before comparison, with unit tests.
- [ ] The rows these made listed are removed from the findings files and the README sums match.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
