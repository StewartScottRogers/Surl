---
id: BL-2591
title: Pin pinned upstream curl's exit for a TFTP upload under an out-of-space fault
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlFetchesFromSurlOverTftpTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2591 — Pin pinned upstream curl's exit for a TFTP upload under an out-of-space fault

## Goal

A live conformance test proves what pinned upstream curl 8.21.0 does when its TFTP upload meets a Surl
`out-of-space` fault rule: the exit code, stderr, and that nothing is stored.

## Context

- Conformance audit, 2026-12-10: no live test covers TFTP under an `out-of-space` fault. TFTP meets the refusal at
  the commit (ADR-0129 Amendment 2 item 2) and answers `TftpPacket.ForError(TftpErrorCode.DiskFull,
  TftpProtocolServer.DiskFullMessage)`, ERROR 3 "Disk full or allocation exceeded"
  (`Protocols/FileTransfer/Surl.Protocol.Tftp.UnitLibrary/TftpWriteTransfer.cs` lines 89-92). The auditor expects
  curl exits 70 (`CURLE_REMOTE_DISK_FULL`). Measure it; do not assume. Note in the test comment which packet the
  ERROR replaced (the OACK, an ACK, or the last ACK).
- Add the test to `Conformance/Surl.Conformance.UnitTests/UpstreamCurlFetchesFromSurlOverTftpTests.cs`
  (`[TestCategory("Integration")]`), following `UploadThenRead_NoDirectory_KeepsTheUploadInMemoryForTheProcessLifetimeOnly`:
  `SurlOnLoopback.StartInMemoryAsync("tftp", ["--allow-uploads", "--fault", "out-of-space;scheme=tftp;path=/<name>"], ...)`
  and `PinnedUpstreamCurl.RunAsync(TestContext, ["-sS", "-T", localFile, surl.UrlOf(name)])`. Prove nothing is
  stored by a follow-up read that fails as a missing file does. Only builds pinned in `UpstreamCurlBuilds.json`;
  never the Curl port.
- If curl exits 0 (the fault unseen), do not add a passing test that pins it: file a `docs` task assigned to Claude
  that decides TFTP's answer in an ADR-0129 amendment, as BL-2544 did for SFTP, and note its ID in this task's Log.

## Acceptance criteria

- [x] `UpstreamCurlFetchesFromSurlOverTftpTests` has a test `Upload_OutOfSpaceFault_<Outcome>` whose comment gives
      the measured exit code, stderr, the packet ERROR 3 replaced, and the pinned build, citing BL-2591.
- [x] It asserts the exit code and the exact trimmed stderr measured, or the follow-up task named above is filed.
- [x] It asserts the upload was not stored (a read of the same name fails as a missing file does).
- [x] The test passes with `dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~UpstreamCurlFetchesFromSurlOverTftpTests"`,
      and `dotnet build Conformance/Surl.Conformance.UnitTests -warnaserror` is clean.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Pinned curl 8.21.0 exits 70 'Disk full or allocation exceeded' on a TFTP upload under out-of-space; read then exits 68; test pins both
