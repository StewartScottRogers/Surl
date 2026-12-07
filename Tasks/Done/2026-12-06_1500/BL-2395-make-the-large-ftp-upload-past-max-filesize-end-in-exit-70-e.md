---
id: BL-2395
title: Make the large FTP upload past max-filesize end in exit 70 every time on macOS
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Protocol.Ftp.UnitLibrary, Protocols/FileTransfer/Surl.Protocol.Ftp.UnitTests, Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs]
requirement: none
created: 2026-12-04
completed: 2026-12-04
---
# BL-2395 — Make the large FTP upload past max-filesize end in exit 70 every time on macOS

## Goal

Pinned upstream curl uploading a large file past `--max-filesize` to Surl's FTP server exits 70 (remote disk full) on every run on macOS, never 55 (send failure: broken pipe).

## Context

`Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs`'s
`Upload_LargeFilePastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` failed once on
2026-12-04 in the "Conformance against the published osx-x64" job of PR #176 (run
47440326640, job 145425859007): curl exited 55 with "Send failure: Broken pipe" instead of
70. Linux, Windows and macOS arm64 passed the same commit (fa245ddb3; CI run 47437788042).

BL-2370 (commit 08f92c74a, "discard a refused upload until the client stops sending")
fixed this race and CI confirmed it once on macOS (run 47404961630). ADR-0052 amendment 1
says exit 70 needs the rest of the upload drained before the data connection closes, else
curl's write hits a reset and it exits 55. The osx-x64 failure shows a window is still
open: find where the server can still close or reset the data connection while curl is
writing (the discard loop's end condition, a timeout, the control-connection 552 racing
the data-connection close, or socket linger on macOS), and close it.

Upstream curl is the only oracle; measure with `Record-CurlExchange.ps1` and a pinned build
only. Start from BL-2370's and BL-2286's task files in `Tasks/Done` and ADR-0052.

## Acceptance criteria

- [x] The cause of the 55 on osx-x64 is named in Notes, with the code path it comes from.
- [x] The FTP server change (if one is needed) has unit tests in `Surl.Protocol.Ftp.UnitTests` that drive the race deterministically, and the library stays at 100% line and branch coverage.
- [x] `Upload_LargeFilePastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` and its explicit-TLS twin pass in CI on Windows, Linux, macOS arm64 and the published osx-x64 binary, in one dispatched run (run id recorded in Notes).

## Notes

- Cause: ADR-0052 Amendment 4. The 6 s failure rules out the 30 s bound; the only other early exit of the refused-upload discard is the 2 s idle bound, which measured how long a read waited, so a starved runner read as a finished client and the close reset a live upload (curl 55). Inferred, not measured on macOS.
- Fix: DataConnectionUploadStream idle 2 s to 10 s, overall 30 s to 60 s; new test ClientStallsForSeveralSeconds_KeepsWaitingForIt; Ftp tests 607 passed, Measure-CodeQuality 0 failing members.
- Third criterion (CI on all platforms) waits on the dispatched run.

## Log

- 2026-12-04: Created.
- 2026-12-04: Backlog -> Doing.
- 2026-12-04: Doing -> Blocked. Waiting for run:47448423564 (ci.yml)
- 2026-12-04: Run 47448423564 passed on Windows, Linux and macOS arm64 at 46f55bcb0; PR #177's checks (osx-x64 conformance included) passed and it merged as 058f0c1e7. Those are two runs, so the last criterion is still open. Waiting for run:47458003059 (release.yml dry run on factory/phase-1: conformance against the published binary on win-arm64, linux-x64, linux-arm64, osx-arm64 and osx-x64 in one run).
- 2026-12-04: Run 47458003059 (release.yml dry run at 126e4529a, which holds the fix) passed conformance against the published binary on win-arm64, linux-x64, linux-arm64, osx-arm64 and osx-x64. No job logged either test as skipped or failed. Windows x64 passed in run 47448423564; release.yml runs win-x64's conformance only locally (ADR-0085 decision 2).
- 2026-12-04: Blocked -> Doing. Run 47458003059 completed
- 2026-12-04: Doing -> Done. Run 47458003059 passed on every published platform
