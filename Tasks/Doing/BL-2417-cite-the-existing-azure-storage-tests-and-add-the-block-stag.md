---
id: BL-2417
title: Cite the existing Azure Storage tests and add the block staging expiry and wrong-verb-without-credentials tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2416]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests, Documentation/Conformance/Extended/AzureStorage.md]
requirement: none
created: 2026-12-05
completed:
---
# BL-2417 — Cite the existing Azure Storage tests and add the block staging expiry and wrong-verb-without-credentials tests

## Goal

Five AzureStorage matrix rows cite the tests that prove them, two with new tests.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first; if one is wrong, say so in the Log and skip it.

1. **RequestHeaders-2** (411 without Content-Length) cites only Path - Update. Also cite `AzurePutBlobTests.ServeAsync_PutBlobWithoutAContentLength_Is411MissingContentLengthHeader` and `AzureBlockUploadTests.ServeAsync_BlockWritesWithoutALength_Are411MissingContentLengthHeader`.
2. **Surl-Store-3** cites only the Data Lake `409 PathConflict`. Also cite `AzurePutBlobTests.ServeAsync_PutBlobWhoseFolderIsAFile_Is409InvalidResourceName` and `ServeAsync_PutBlobOverAFolder_Is409InvalidResourceName`.
3. **Surl-Blocks-1**: cite `AzureBlockUploadTests.ServeAsync_PutBlockWithTheStagingAreaFull_Is503ServerBusy` for the 503, and add a block-staging 7-day test (stage a block, advance the clock past 7 days, start another staging, the first block is gone).
4. **Surl-Operations-1** "judged after authentication": add `ServeAsync_UnsupportedMethodWithoutCredentials_Is401Not405`.

## Acceptance criteria

- [ ] RequestHeaders-2 and Surl-Store-3 cite the tests named above.
- [ ] Surl-Blocks-1 cites the 503 test and a new passing 7-day block-staging test.
- [ ] Surl-Operations-1 cites a new passing wrong-verb-without-credentials test.
- [ ] No production file changes.
- [ ] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
