---
id: BL-2447
title: Test an S3 multipart upload whose parts together pass --max-filesize
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Documentation/Conformance/Extended/S3.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2447 — Test an S3 multipart upload whose parts together pass --max-filesize

## Goal

S3:Surl-Limits-2's "completed object past --max-filesize" claim is either proved by a test or re-worded to what is enforced.

## Context

`Documentation/Conformance/Extended/S3.md` row S3:Surl-Limits-2 says "a body, part or completed object past `--max-filesize` is `400 EntityTooLarge`, then close" and admits "no test completes a multipart upload whose parts together pass `--max-filesize`: the refusal comes on the part that crosses it" (`S3UploadPartTests.ServeAsync_PartsTogetherPastMaxFilesize_Are400EntityTooLargeAndAbortTheUpload`). Check in `Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary` every way an object can be assembled - UploadPart, UploadPartCopy if served, re-uploading a part number with a larger body, CompleteMultipartUpload naming a subset or reordering parts, CopyObject - for a path that lets a completed object exceed the limit without a refused part. For each path that exists, add a test asserting the refusal. If CompleteMultipartUpload can never see an object past the limit, re-word the row to say the limit is enforced on each part as the running total crosses it, so no completed object exceeds it, and cite the tests that prove each path.

Found by the matrix-assertion audit of 2026-12-05; the row names this gap instead of claiming it. Rules: add tests only and change no production code. If a new test fails, or a path completes an object past the limit, leave the test out, change neither code nor row, and file a task naming the failure. Read the code and ADRs; do not recall.

## Acceptance criteria

- [x] Every way of assembling an S3 object past `--max-filesize` is shown by a test to be refused, and S3:Surl-Limits-2 cites them.
- [x] S3:Surl-Limits-2 says where the limit is enforced and no longer carries the "no test completes" note.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. S3:Surl-Limits-2 now cites tests proving no multipart assembly path completes an object past --max-filesize
