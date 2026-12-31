---
id: BL-3203
title: Pin upstream curl's chown and chgrp answer per platform in the SFTP quote tests
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs, Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3203 — Pin upstream curl's chown and chgrp answer per platform in the SFTP quote tests

## Goal

The SFTP `chown` and `chgrp` quote tests pass in CI on Windows, Linux and macOS, each platform pinning what upstream curl does there.

## Context

Found by CI run 52915085151 (factory/phase-1, commit 7c4bab984b); it blocks merges to `master`. `UpstreamCurlTransfersFilesWithSurlOverSftpTests.Quote_AcceptedOrFailureAllowed_DownloadsTheFile` fails on ubuntu-latest and macos-latest for `chown 1000 /a.txt` and `chgrp 1000 /a.txt`: curl exits 21 with `curl: (21) Syntax error: chown uid not a number`. It passes on Windows. BL-3114 added the rows expecting 0.

Likely cause, to verify against `curl-8_21_0` `lib/vssh` before pinning: curl refuses the number itself where `ULONG_MAX` is 64-bit, so this is upstream's behaviour and not a `surl` defect. If it is a `surl` defect, fix `surl` instead. Windows keeps exit 0; other platforms get their own test method (CLAUDE.md, "Tests pass on Windows, Linux and macOS"). Check the mirrored Curl port test and `Documentation/Conformance/Conformance-Off-Windows.md`, which names these methods.

## Acceptance criteria

- [ ] Each platform's answer for `chown` and `chgrp` is pinned in its own test, with the cause recorded in the test's comment or an ADR amendment.
- [ ] `dotnet build -warnaserror` is clean and the two test files pass with `dotnet test` on Windows.
- [ ] A `ci.yml` run of `factory/phase-1` passes the Conformance tests on ubuntu-latest and macos-latest.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
