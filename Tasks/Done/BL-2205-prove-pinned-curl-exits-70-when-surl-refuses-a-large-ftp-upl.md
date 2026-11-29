---
id: BL-2205
title: Prove pinned curl exits 70 when surl refuses a large FTP upload past --max-filesize
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-2210]
touches: [Conformance/Surl.Conformance.UnitTests]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-29
---
# BL-2205 — Prove pinned curl exits 70 when surl refuses a large FTP upload past --max-filesize

## Goal

An integration test shows pinned upstream curl 8.21.0 exiting 70 when a live `surl` refuses an FTP upload far larger than `--max-filesize`.

## Context

ADR-0052 Amendment 1 (BL-2187): after a reset of the data connection curl exits 55 for an upload it is still sending, after a graceful close 70, provided it finishes within the two-second lingering close (measured against `Record-CurlExchange.ps1`: 64 MiB on Windows loopback drained in 57 ms plain, 159 ms TLS). The existing `Upload_PastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` in `UpstreamCurlUploadsToSurlOverFtpTests` uploads a file curl has sent whole before the refusal, so it passes either way. Linux and macOS were not measured; pin each platform's answer in its own test if it differs.

## Acceptance criteria

- [x] A test in `UpstreamCurlUploadsToSurlOverFtpTests` uploads a 64 MiB file to `surl --allow-uploads --max-filesize 4` and asserts exit 70 and that no file was written.
- [x] A second test does the same over `--self-signed` with `-k --ssl-reqd` and an account, asserting exit 70.
- [x] Both pass with the pinned Windows reference build (`dotnet test --filter` naming them), and the run's result is recorded in this task's Log.

## Notes

- Tests: `Upload_LargeFilePastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` and `Upload_LargeFilePastMaxFilesizeOverExplicitTls_ExitsRemoteDiskFullAndWritesNothing`. The first also passes `--allow-anonymous` (added by the class's `StartSurlAsync`), so curl can log in; the second starts surl with an account and no anonymous login, and also asserts no file was written.
- The existing small-file test is kept: it covers an upload sent whole before the refusal.
- Checked that the new tests can fail: with `FtpCommandResponder.RefuseTooLargeUploadAsync` temporarily resetting the data connection (not committed), both exited 55 (`curl: (55) Send failure: Connection was reset`) and the small-file test still exited 70.
- Linux and macOS are not measured: a lane cannot, and CI cannot see these tests until the shift pushes them. Both tests run there with the same expectation; BL-2284 reads the CI answer.
- No `Integration` mirror was added to `CurlPortBesideUpstreamCurlOverFtpTests`; that is the Curl port's last-phase comparison, not part of this task.
- Gates: build 0 warnings; `dotnet format --verify-no-changes` clean; fast tests 31576 passed, 0 failed, 3 skipped; FTP `Integration` conformance tests (excluding the Curl port comparisons) 61 passed, 0 failed, 3 skipped. The other `Integration` tests were not run: only this test class changed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed by BL-2187 to prove ADR-0052 Amendment 1 with pinned curl.
- 2026-11-28: Depends on BL-2210, which took the graceful data-connection close when BL-2204 was split.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: `dotnet test --filter "FullyQualifiedName~UpstreamCurlUploadsToSurlOverFtpTests"` with the pinned Windows reference build (SHA-256 0E773709...CCA8778): 15 passed, 0 failed, in six runs; each run covers both new tests, and the logged run shows curl exit 70 plain and over --ssl-reqd.
- 2026-11-29: Doing -> Done. Pinned curl 8.21.0 exits 70 when a live surl refuses a 64 MiB FTP upload past --max-filesize, plain and over --ssl-reqd, and nothing is written
