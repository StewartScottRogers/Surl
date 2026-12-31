---
id: BL-3197
title: Pass upstream's FTP cases 505, 766 and 1599 on linux-x64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests, Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3197 — Pass upstream's FTP cases 505, 766 and 1599 on linux-x64

## Goal

Upstream cases 505, 766 and 1599 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). 505: Surl answers 550 Not permitted to RNFR and curl exits 21 where the case expects RNTO. 766: the protocol differs at line 6, curl sent SIZE 766 where the case expects no line. 1599: curl sends USER with an empty name and Surl answers 501.

## Acceptance criteria

- [x] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

2026-12-31: CI run 52921290418 (commit `686ee12f`) records 505, 766 and 1599 as pass on linux-x64; all are listed and the row moved.

All three differences were in the upstream test case server, not in shipped `surl`, whose behaviour is unchanged
(`USER` with no name is still `501`, `RNFR`/`RNTO` still need `--allow-uploads`, a data connection is still dialled
only for a transfer).

- 505: the case server holds no file and allows no upload, so `RNFR` was `550`. Upstream's test server renames
  nothing and says it has: the case server now answers `RNFR` `350` and `RNTO` `250`.
- 766: upstream's test server connects to the `EPRT`/`PORT` target at once, so curl accepts and its sockopt callback
  refuses before `SIZE`. The case server now dials before it answers (not under `NODATACONN*`).
- 1599: upstream's test server takes any `USER`; the case server now takes an empty name.

FTP library coverage: 100% line and branch. The 22 upstream cases that use `--ftp-port` or `-P` were run on win-x64
with pinned curl 8.21.0 after the change: 20 pass, 2 skip, none fail. 505, 766 and 1599 need the libtests binary
pinned only for linux, so only a ci.yml run can prove them.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Waiting for a ci.yml run of factory/phase-1: libtest cases 505, 766 and 1599 run on linux-x64 only. The fix is landed; after the run, add the passing cases to upstream-test-cases-passing.linux-x64.txt and move the pass-rate row.
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Cases 505, 766 and 1599 pass on linux-x64 (CI run 52921290418)
