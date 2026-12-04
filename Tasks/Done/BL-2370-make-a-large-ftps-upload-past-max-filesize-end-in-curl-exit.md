---
id: BL-2370
title: Make a large FTPS upload past --max-filesize end in curl exit 70, not 55 Broken pipe, on macOS
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests, Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2370 — Make a large FTPS upload past --max-filesize end in curl exit 70, not 55 Broken pipe, on macOS

## Goal

When pinned curl uploads a file past `--max-filesize` to Surl over FTP, plain or explicit TLS, curl exits 70 (remote disk full) on every platform and every run, instead of sometimes exiting 55 on macOS.

## Context

`UpstreamCurlUploadsToSurlOverFtpTests.Upload_LargeFilePastMaxFilesize*_ExitsRemoteDiskFullAndWritesNothing` (Conformance/Surl.Conformance.UnitTests) has failed twice on the Release workflow's "Conformance against the published osx-x64" job, each time with `curl: (55) Send failure: Broken pipe`, expected 70, actual 55:
- the v0.1.16 release run 47122137197 (2026-12-03): the plain-FTP test;
- run 47389575856 attempt 2 (2026-12-04, PR #174 at commit 48cba9ef0): the explicit-TLS test, after 4 s.

The pass on a rerun suggests a race. Surl refuses the upload (it answers 552 and closes the data connection) while curl is still writing, so curl's next send gets EPIPE before it reads the 552. ADR-0052 Amendment 1 already says the answer depends on timing. BL-2205 and BL-2286 (Tasks/Done) measured exit 70 on all three platforms, each test run twice.

Decide from upstream curl's behaviour and the FTP specification what a faithful server does here, and record it as an ADR-0052 amendment. One option is for the server to keep reading and discarding the data connection until the client stops, then answer 552, so the client always reads the refusal. Upstream curl is the only oracle. Measure with `Record-CurlExchange.ps1` and pinned builds only.

## Acceptance criteria

- [x] The ADR-0052 amendment states the cause and the decision, with the measurements behind it.
- [x] The FTP server change, if any, is covered by fast tests, and the Ftp library passes `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary`.
- [x] Both conformance tests pass 30 runs in a row on Windows under CPU load, and Notes record the counts. Notes also say what still needs a macOS CI run to confirm.
- [x] The whole-solution build is clean and the fast tests are green.

## Notes

- Cause and decision: ADR-0052 Amendment 3. The refused upload's data connection is now read and discarded until the client half-closes, is silent for 2 s, or 30 s pass, before the graceful close and the 552. Before, the 2 s lingering close (ADR-0021) ran out while a slow macOS runner was still sending 64 MiB, and the close became a reset (curl 55).
- Change: `DataConnectionUploadStream.OpenIfUnopenedThenCloseConnectionAsync` (4 new fast tests; Ftp unit tests 606 passed; `Measure-CodeQuality.ps1 -Library Surl.Protocol.Ftp.UnitLibrary`: 0 failing members).
- Both conformance tests (`Upload_LargeFilePastMaxFilesize*`, pinned Windows curl 8.21.0) passed 30 runs in a row on Windows, each run both tests (60 passes, 0 failures), under 24 CPU-burner processes on a 32-logical-processor machine.
- Still needs a macOS CI run (Release "Conformance against the published osx-x64", or ci.yml with attempts=2) to confirm exit 70 there; the macOS cause is inferred from Amendment 1's Windows measurements, not measured on macOS.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-04: Doing -> Done. A refused FTP upload is discarded until the client stops, so pinned curl exits 70 not 55; 30 loaded Windows runs pass, macOS CI to confirm
- 2026-12-04: Confirmed on macOS: CI run 47404961630 (attempts=2, commit a4505380f) passed both Upload_LargeFilePastMaxFilesize tests on macos-latest and ubuntu-latest in both attempts (4 of 4 each).
