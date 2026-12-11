---
id: BL-2590
title: Measure and pin static-curl 8.21.0's empty SMB upload under an out-of-space fault
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSmbTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2590 — Measure and pin static-curl 8.21.0's empty SMB upload under an out-of-space fault

## Goal

A live conformance test records what the pinned SMB-capable upstream curl 8.21.0 does when it uploads an empty file to
a Surl with an `out-of-space` fault rule, so the SFTP gap BL-2587 decides is known to exist or not for SMB.

## Context

- Conformance audit, 2026-12-10. SMB asks the fault rules before each write (ADR-0129 Amendment 2 item 2), and the
  close after a refused write answers the no-space status again. If curl sends no SMB write for an empty file, the
  refusal would come only at the close, the same gap as SFTP. The auditor expects SMB is fine; measure, do not assume.
- Add the test beside `Upload_OutOfSpaceFault_Exits25AndStoresNothing` (line 244) in
  `Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSmbTests.cs`, with the same
  `AccountOptions`, fault form `out-of-space;scheme=smb;path=/files/<name>`, and `RunCurlAsync`, which runs the
  pinned static-curl 8.21.0 through `PinnedUpstreamCurl.RunForProtocolAsync(TestContext, "smb", ...)`. Only builds
  pinned in `UpstreamCurlBuilds.json`; never the Curl port.
- BL-2593 edits the comment on the neighbouring test in the same file; the two only serialise.

## Acceptance criteria

- [x] `UpstreamCurlTransfersFilesWithSurlOverSmbTests` has a test `Upload_EmptyFileOutOfSpaceFault_<Outcome>` with a
      comment stating the measured exit code, stderr and stored state and naming static-curl 8.21.0 and BL-2590.
- [x] If curl exits non-zero and nothing is stored, the test asserts that exit code, the exact trimmed stderr and
      that the file does not exist under `ServedPath`.
- [x] If curl exits 0 (the fault unseen), the test is not added as passing; instead a `docs` task assigned to Claude
      is filed to decide SMB's answer in an ADR-0129 amendment, and its ID is written in this task's Log.
- [x] Any test added passes with `dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~UpstreamCurlTransfersFilesWithSurlOverSmbTests"`,
      and `dotnet build Conformance/Surl.Conformance.UnitTests -warnaserror` is clean.

## Notes

Measured 2026-12-10 with static-curl 8.21.0: an empty file uploaded over SMB under out-of-space exits 25, stderr 'curl: (25) Upload failed (at start/before it took off)', nothing stored. No SMB gap, so no follow-up task. The exit-0 criterion did not apply.

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Doing -> Done. Static-curl 8.21.0 exits 25 with nothing stored for an empty SMB upload under out-of-space; pinned in a live test, no SMB gap
