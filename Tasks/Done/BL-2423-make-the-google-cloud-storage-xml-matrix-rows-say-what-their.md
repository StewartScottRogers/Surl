---
id: BL-2423
title: Make the Google Cloud Storage XML matrix rows say what their tests assert and add the multipart x-goog-hash test
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Documentation/Conformance/Extended/GoogleCloudStorage.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2423 — Make the Google Cloud Storage XML matrix rows say what their tests assert and add the multipart x-goog-hash test

## Goal

Four `GoogleCloudStorage.md` rows claim only what their cited tests assert.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first. BL-2424 works the JSON matrix in the same test project after this one.

1. **Surl-Operations-2 (stale)** lists "`POST` uploads" as `400 NotImplemented`, but multipart and resumable POSTs are served (`GcsMultipartUploadTests.cs:304-307`, `GcsResumableUploadTests.cs:247`). Re-word to "a `POST` that is no multipart or resumable upload".
2. **XmlApi-Multipart-3**: no part test sends an `x-goog-hash` request header. Add `GcsMultipartUploadTests.ServeAsync_UploadPartWithAMismatchedXGoogHash_Is400BadDigestAndRecordsNoPart`, and a malformed-hash `InvalidHash` case if the code answers one.
3. **V4Signing-Credential-1** "checked against a random secret so it takes the same time": nothing asserts it. Drop the clause, or cite a Surl.Authentication test that proves it if one exists (do not add tests outside this project).
4. **V4Signing-Date-1 and V4Signing-Payload-1**: cite the `GoogleV4HmacAuthenticationMethodTests` that assert them — `VerifyAsync_DateOutsideTheAllowedSkew_IsForbiddenAsClockSkew`, `VerifyAsync_DateFifteenMinutesOff_IsAccepted`, `VerifyAsync_DateNotTheScopesDayButWithinTheWindow_IsForbiddenAsClockSkew`; `VerifyAsync_NeitherGoogDateNorDate_IsForbiddenAsMissingRequestDate`, `VerifyAsync_NoContentHash_IsForbiddenAsMissingPayloadHash`.

## Acceptance criteria

- [x] Surl-Operations-2 no longer lists served POST uploads as NotImplemented.
- [x] The x-goog-hash part test exists, passes and is cited in XmlApi-Multipart-3.
- [x] V4Signing-Credential-1, Date-1 and Payload-1 claim only what their cited tests assert.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Four GCS matrix rows aligned with their tests; x-goog-hash multipart part tests added; 32427 fast tests pass
