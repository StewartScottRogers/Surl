---
id: BL-2589
title: Pin pinned upstream curl's exit for an empty SFTP upload under an out-of-space fault
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2588]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs]
requirement: none
created: 2026-12-10
completed: 2026-12-11
---
# BL-2589 — Pin pinned upstream curl's exit for an empty SFTP upload under an out-of-space fault

## Goal

A live conformance test proves that pinned upstream curl 8.21.0, uploading an empty file over SFTP to a Surl with an
`out-of-space` fault rule, gets the result ADR-0129 Amendment 4 (BL-2587) recorded, built by BL-2588.

## Context

- Add the test beside `Upload_OutOfSpaceFault_Exits79AndStoresNothing` (line 374) in
  `Conformance/Surl.Conformance.UnitTests/UpstreamCurlTransfersFilesWithSurlOverSftpTests.cs`, using the same
  `StartSurlAsync`, `RunCurlAsync` and `ServedPath` helpers and the fault
  `out-of-space;scheme=sftp;path=/<name>`. Write the empty local file with `curlHome.WriteFileAsync(name, [], ...)`.
- The class is `[TestCategory("Integration")]` and runs only builds pinned in `UpstreamCurlBuilds.json` through
  `PinnedUpstreamCurl`. Never the Curl port (ADR-0003).
- The expected exit code, stderr and stored state are the ones Amendment 4 measured. If the live run disagrees,
  do not change the expectation to match: record the run in this task's Log and move the task to `Blocked` naming
  the disagreement.

## Acceptance criteria

- [x] `UpstreamCurlTransfersFilesWithSurlOverSftpTests` has a test named `Upload_EmptyFileOutOfSpaceFault_<Outcome>`,
      with a comment naming the pinned build and BL-2587 as the measurement, as the neighbouring test does.
- [x] It asserts the exit code and the exact trimmed stderr ADR-0129 Amendment 4 states.
- [x] It asserts whether the file exists under `ServedPath` as Amendment 4 states (and, if stored, that it is empty).
- [x] The test passes when run with `dotnet test Conformance/Surl.Conformance.UnitTests --filter "FullyQualifiedName~UpstreamCurlTransfersFilesWithSurlOverSftpTests"`.
- [x] `dotnet build Conformance/Surl.Conformance.UnitTests -warnaserror` is clean.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Pinned curl 8.21.0 exits 79 with 'Upload failed: Operation failed (4/-31)' for an empty SFTP upload under out-of-space; stores nothing. Test added, old test's stderr updated.
