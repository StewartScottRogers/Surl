---
id: BL-2571
title: Sftp_Quote_Unsupported_Exits21 fails: upstream curl exits 0 for sftp -Q chmod
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2571 — Sftp_Quote_Unsupported_Exits21 fails: upstream curl exits 0 for sftp -Q chmod

## Goal

The Integration test `Sftp_Quote_Unsupported_Exits21` passes again, because either its expectation or Surl's SFTP answer to `-Q "chmod 0600 /a.txt"` matches what pinned upstream curl 8.21.0 and the SFTP specification say is right.

## Context

Found by BL-2563 (2026-12-10): in `Conformance/Surl.Conformance.CurlPort.UnitTests/CurlPortBesideUpstreamCurlOverSshTests.cs` (it lived in Surl.Conformance.UnitTests before BL-2563), `Sftp_Quote_Unsupported_Exits21` fails: pinned upstream curl exits 0 where the test expects 21 (CURLE_QUOTE_ERROR). It fails the same way at 233bff7d1, before the move, so it is pre-existing. Find when it started failing (git log on the SFTP server and the test), whether Surl now accepts the SETSTAT the quote sends (making the test's name and expectation stale) or answers it wrongly, and decide by upstream curl's behaviour and the SFTP draft, never the Curl port (ADR-0003, ADR-0083: the port's result is not an expected value). Measure with `Record-CurlExchange.ps1` if bytes matter.

## Acceptance criteria

- [x] The Log names the commit where the test started failing and why.
- [x] Either Surl's SFTP answer or the test's expectation (and name) is corrected, justified by pinned upstream curl 8.21.0's exit code and the SFTP specification, with no Curl-port result used as an expected value.
- [x] The test passes when run with its Integration category, and coverage of any changed library is 100% (`Measure-CodeQuality.ps1 -Library`).

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Started 18:08 (lane subagent).
- 2026-12-10: Cause: 3ee7416fd (BL-2363, 2026-12-03) made Surl answer SETSTAT with PERMISSIONS (chmod) successfully, so upstream curl 8.21.0 exits 0 for `-Q "chmod 0600 /a.txt"`; that commit moved the chmod row from Quote_Unsupported_Exits21 to Quote_AcceptedOrFailureAllowed_DownloadsTheFile in UpstreamCurlTransfersFilesWithSurlOverSftpTests, but the mirror in CurlPortBesideUpstreamCurlOverSshTests (then in Surl.Conformance.UnitTests) was not updated. Surl's answer is right (SFTP: SETSTAT with PERMISSIONS is a valid request); the test was stale.
- 2026-12-10: Fix: moved the chmod DataRow in CurlPortBesideUpstreamCurlOverSshTests from Sftp_Quote_Unsupported_Exits21 to Sftp_Quote_AcceptedOrFailureAllowed_DownloadsTheFile (expects exit 0 and the file bytes, judged beside pinned upstream curl). Test-only change; no production library changed, so no coverage run. No Curl-port result is used as an expected value. Sftp_Quote tests run: 19 passed, 0 failed.
- 2026-12-10: Doing -> Done. The mirror test now expects exit 0 for sftp -Q chmod, as pinned upstream curl and Surl agree since BL-2363
