---
id: BL-3198
title: Pass upstream's libtest cases 753 and 2100 on linux-x64
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UpstreamTestCases.UnitLibrary, Conformance/Surl.Conformance.UpstreamTestCases.UnitTests, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3198 — Pass upstream's libtest cases 753 and 2100 on linux-x64

## Goal

Upstream cases 753 and 2100 pass on linux-x64.

## Context

Found by BL-3175 and BL-3178. Evidence: CI run 52884560699 (factory/phase-1, commit 5436e453, artifact upstream-test-case-results-linux-x64; its upstream-test-case-failures.linux-x64.txt holds curl stderr and the server log of each). 753: the runner stopped curl after 60 s. 2100 (DoH): curl exits 6, Could not resolve host foo.example.com, and no request head was read.

## Acceptance criteria

- [x] A ci.yml run of factory/phase-1 records these cases as pass, and they are added to upstream-test-cases-passing.linux-x64.txt with the pass-rate row moved; or an exclusions row or ADR says why one cannot pass.

## Notes

- 2026-12-31: CI run 52921290418 (commit `686ee12f`) records 753 and 2100 as pass on linux-x64; both are listed and the row moved.

- 753: lib753 waits for the header line "230 Welcome you silly person", ftpserver.pl's own answer to PASS; Surl's FTP
  upstream-case server half answered "230 Logged in", so the test never went on and was stopped after 60 s. That half
  now answers with upstream's line; the shipped server is unchanged.
- 2100: the DoH reply `<data1 base64="yes">` was sent as base64 text. Upstream's server `getpart` decodes it
  (tests/server/getpart.c); `UpstreamTestCasePart.ContentAsServed` now does, for every reply part.
- Neither case runs on Windows (both need the linux-x64 Debug build), so only a ci.yml run can show them pass.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Blocked. Needs a ci.yml run of factory/phase-1 to show 753 and 2100 pass on linux-x64; then add both to the passing list and move the pass-rate row
- 2026-12-31: Blocked -> Doing.
- 2026-12-31: Doing -> Done. Cases 753 and 2100 pass on linux-x64 (CI run 52921290418)
