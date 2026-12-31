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
completed: 2026-12-31
---
# BL-3196 — Pass upstream's FTP wildcard cases 574, 575, 576, 1113 and 1114 on linux-x64

## Goal

Upstream cases 574, 575, 576, 1113 and 1114 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). FTP wildcard downloads (libtest): curl exits 78 after the LIST of fully_simulated/UNIX or DOS and writes no expected output.

## Acceptance criteria

- [x] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

2026-12-31: CI run 52921290418 (commit `686ee12f`) records 574, 575, 576, 1113 and 1114 as pass on linux-x64; all are listed and the row moved.

Cause: the cases CWD into `fully_simulated/UNIX` or `/DOS`, where upstream's `ftpserver.pl` lists and serves a
made-up tree of its own (`tests/directories.pm`, tag `curl-8_21_0`). Surl's FTP server half sent the case's
`<data>`, which these cases have none of, so the listing was empty and curl exited 78.

Fix: `FtpUpstreamTestCaseSimulatedDirectories` ports that tree; below `/fully_simulated` `LIST`, `SIZE` and `RETR`
answer from it. One difference: upstream sends nothing to `RETR` of a name the tree lacks, Surl answers `550`; no
case does that. The FTP library measures 100% line and branch coverage, 0 failing members. libtest programs are
pinned for Linux only, so the pass itself is unproven until a ci.yml run.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Waiting for a ci.yml run of factory/phase-1: libtest cases 574, 575, 576, 1113 and 1114 run on linux-x64 only. The fix is landed; after the run, add the passing cases to upstream-test-cases-passing.linux-x64.txt and move the pass-rate row.
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Cases 574, 575, 576, 1113 and 1114 pass on linux-x64 (CI run 52921290418)
