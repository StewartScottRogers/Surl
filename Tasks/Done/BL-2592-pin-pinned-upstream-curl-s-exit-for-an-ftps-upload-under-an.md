---
id: BL-2592
title: Pin pinned upstream curl's exit for an FTPS upload under an out-of-space fault
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2592 — Pin pinned upstream curl's exit for an FTPS upload under an out-of-space fault

## Goal

Live conformance tests prove that pinned upstream curl 8.21.0 uploading over implicit `ftps://` and over explicit
TLS (`ftp://` with `--ssl-reqd`) to a Surl with an `out-of-space` fault rule exits as the plain FTP upload does.

## Context

- Conformance audit, 2026-12-10: FTPS takes the same STOR path as FTP, whose live test
  `Upload_OutOfSpaceFault_ExitsRemoteDiskFullAndWritesNothing` (line 207 of
  `Conformance/Surl.Conformance.UnitTests/UpstreamCurlUploadsToSurlOverFtpTests.cs`) pins exit 70 and
  `curl: (70) Exceeded storage allocation`. The auditor expects the same over FTPS; measure, do not assume.
- Add the tests to `UpstreamCurlUploadsToSurlOverFtpTests.cs` beside that test. Start Surl over TLS as
  `UpstreamCurlLogsInToSurlOverFtpTests` does (`--self-signed`, curl `-k`; scheme `ftps` for implicit, `ftp` with
  curl `--ssl-reqd` for explicit), plus `--allow-uploads` and `--fault out-of-space;scheme=<scheme>;path=/b.txt`.
  The existing `StartSurlAsync` there hard-codes `ftp`; add a scheme parameter or a second helper. Only builds pinned
  in `UpstreamCurlBuilds.json`; never the Curl port.
- If either run does not exit 70, keep the measured result out of a passing test and file a task to decide it, noting
  its ID in this task's Log.

## Acceptance criteria

- [x] `UpstreamCurlUploadsToSurlOverFtpTests` has `UploadOverImplicitFtps_OutOfSpaceFault_ExitsRemoteDiskFullAndWritesNothing`
      asserting exit 70, stderr `curl: (70) Exceeded storage allocation`, and no `b.txt` under `ServedPath`.
- [x] It has `UploadOverExplicitTls_OutOfSpaceFault_ExitsRemoteDiskFullAndWritesNothing` with the same three assertions.
- [x] Each test carries a comment naming the pinned build it was measured with and BL-2592.
- [x] Both pass with `dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~UpstreamCurlUploadsToSurlOverFtpTests"`,
      and `dotnet build Conformance/Surl.Conformance.UnitTests -warnaserror` is clean.

## Notes

Both FTPS variants exit 70 with the plain-FTP stderr, measured with pinned curl 8.21.0; no follow-up needed.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Pinned curl 8.21.0 exits 70 for FTPS uploads (implicit and explicit TLS) under an out-of-space fault; both pinned in conformance tests
