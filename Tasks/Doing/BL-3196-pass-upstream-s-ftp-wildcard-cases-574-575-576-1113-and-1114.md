---
id: BL-3196
title: Pass upstream's FTP wildcard cases 574, 575, 576, 1113 and 1114 on linux-x64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3196 — Pass upstream's FTP wildcard cases 574, 575, 576, 1113 and 1114 on linux-x64

## Goal

Upstream cases 574, 575, 576, 1113 and 1114 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). FTP wildcard downloads (libtest): curl exits 78 after the LIST of fully_simulated/UNIX or DOS and writes no expected output.

## Acceptance criteria

- [ ] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
