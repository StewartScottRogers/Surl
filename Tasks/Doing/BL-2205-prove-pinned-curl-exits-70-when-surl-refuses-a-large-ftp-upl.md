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
completed:
---
# BL-2205 — Prove pinned curl exits 70 when surl refuses a large FTP upload past --max-filesize

## Goal

An integration test shows pinned upstream curl 8.21.0 exiting 70 when a live `surl` refuses an FTP upload far larger than `--max-filesize`.

## Context

ADR-0052 Amendment 1 (BL-2187): after a reset of the data connection curl exits 55 for an upload it is still sending, after a graceful close 70, provided it finishes within the two-second lingering close (measured against `Record-CurlExchange.ps1`: 64 MiB on Windows loopback drained in 57 ms plain, 159 ms TLS). The existing `Upload_PastMaxFilesize_ExitsRemoteDiskFullAndWritesNothing` in `UpstreamCurlUploadsToSurlOverFtpTests` uploads a file curl has sent whole before the refusal, so it passes either way. Linux and macOS were not measured; pin each platform's answer in its own test if it differs.

## Acceptance criteria

- [ ] A test in `UpstreamCurlUploadsToSurlOverFtpTests` uploads a 64 MiB file to `surl --allow-uploads --max-filesize 4` and asserts exit 70 and that no file was written.
- [ ] A second test does the same over `--self-signed` with `-k --ssl-reqd` and an account, asserting exit 70.
- [ ] Both pass with the pinned Windows reference build (`dotnet test --filter` naming them), and the run's result is recorded in this task's Log.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Filed by BL-2187 to prove ADR-0052 Amendment 1 with pinned curl.
- 2026-11-28: Depends on BL-2210, which took the graceful data-connection close when BL-2204 was split.
- 2026-11-29: Backlog -> Doing.
