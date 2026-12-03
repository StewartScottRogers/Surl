---
id: BL-2335
title: Measure pinned curl 8.21.0 uploading to a read-only file over SFTP, SCP, FTP, TFTP
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2323, BL-2324, BL-2328, BL-2329]
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2335 — Measure pinned curl 8.21.0 uploading to a read-only file over SFTP, SCP, FTP, TFTP

## Goal

An `Integration` test class in `Surl.Conformance.UnitTests` runs the pinned reference curl 8.21.0 uploading to a read-only file in Surl's data directory over `sftp`, `scp`, `ftp` and `tftp`, and pins curl's exit code (9, 25, 25, 69) and the file's unchanged bytes for each.

## Context

The 2026-12-03 audit (HEAD a5f4b331f) found curl exit 0 (SFTP, false success), late refusal (SCP),
18 (FTP) and 28 (TFTP) for an upload to a read-only file; BL-2323, BL-2324, BL-2328 and BL-2329
fix the server. This task proves the fix end to end with the reference build
`C:\Program Files\Git\mingw64\bin\curl.exe` (SHA-256
`0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`), located through
`UpstreamCurlLocator` as the existing classes do. Model it on
`UpstreamCurlUploadsToSurlOverFtpTests.cs` and `UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs`:
same server start, same `Assert.Inconclusive` when the pinned build is absent. Make the file
read-only through BL-2322's `ContentStore` control member or, for a disk-backed server, the file
system (Windows read-only attribute / mode `0444` elsewhere), so the test runs on all three CI
platforms. Expected codes come from https://curl.se/libcurl/c/libcurl-errors.html and the audit's
recordings; if a measured code differs from the one written here, pin what curl 8.21.0 does, say so
in the Notes, and file a task if Surl is wrong.

Stand-in: none of Surl's surface changes; this is evidence.

## Acceptance criteria

- [x] A new class `UpstreamCurlUploadsToAReadOnlyFileOnSurlTests` (TestCategory `Integration`) exists with one test per scheme: `sftp` exit 9, `scp` exit 25, `ftp` exit 25, `tftp` exit 69, each asserting the file's bytes unchanged afterwards.
- [x] Each test also asserts the upload of the same bytes to a writable file beside it exits 0, so a test cannot pass by refusing everything.
- [x] The class runs green on Windows with the pinned build (`dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~UpstreamCurlUploadsToAReadOnlyFileOnSurlTests"`), the run's date and build SHA-256 written in the Notes.
- [x] No test is Windows-only unless marked `[OSCondition(OperatingSystems.Windows)]` with a twin for the other platforms; `dotnet build Conformance/Surl.Conformance.UnitTests -warnaserror` is clean.

## Notes

HTTP and SMB are measured in BL-2336 with the pinned static build.

Measured 2026-12-03 on Windows with the pinned curl 8.21.0 (SHA-256 0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778): all four tests pass, exit codes as written (sftp 9, scp 25, ftp 25, tftp 69), file bytes unchanged, writable twin exits 0. No measured code differed from the task text.

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing. Claimed by a Claude subagent (coordinator session)
- 2026-12-03: Doing -> Done. Integration tests pin curl 8.21.0 exits 9/25/25/69 uploading to a read-only file over sftp/scp/ftp/tftp
