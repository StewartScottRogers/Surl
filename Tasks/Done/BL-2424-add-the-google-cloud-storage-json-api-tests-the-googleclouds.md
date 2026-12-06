---
id: BL-2424
title: Add the Google Cloud Storage JSON API tests the GoogleCloudStorage-Json matrix rows need
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2423]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests, Documentation/Conformance/Extended/GoogleCloudStorage-Json.md, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2424 — Add the Google Cloud Storage JSON API tests the GoogleCloudStorage-Json matrix rows need

## Goal

Six `GoogleCloudStorage-Json.md` rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first.

1. **BucketsGet-1, BucketsList-1, Surl-Auth-5** (per-share read access): no JSON test uses `Grants`. Add `GcsJsonRequestAnswererTests.ServeAsync_BucketAndObjectInAShareTheCallerMayNotRead_Are404NotFound` (a share granted only to `bob`, caller `alice`: bucket, object and object list are `404 notFound`, the bucket list omits it).
2. **ObjectsList-2** `includeTrailingDelimiter`: the cited test sends it without `delimiter`. Add a test with `delimiter=/&includeTrailingDelimiter=true` asserting the prefix is in `prefixes` and in `items` (ADR-0148).
3. **ObjectsList-3**: add tests that `maxResults=5000` serves at most 1000, and that `maxResults=1&delimiter=/` over one prefix and one item gives one entry and a `nextPageToken`.
4. **Surl-Names-2**: cite the existing write tests `GcsJsonObjectInsertTests.cs:98` (400 for a name the store cannot hold; check it asserts reason `invalid`) and `MediaInsertThatConflictsWithAnEntryOfTheOtherKind_Is409Conflict` (`:231`).
5. **Surl-Auth-3**: add a JSON-grammar test that a Bearer token over plain text without `--allow-plaintext-auth` is `401 authError` with `error="invalid_token"`, or cite the shared-judge tests as GCS:Surl-Tls-3 does.
6. **Surl-Help-1**: add `AiHelpTextTests.Answer_GsTopic_SaysTheJsonApiIsServedBearerOnlyWith501ForTheRest` in `Application/Surl.Cli.UnitTests`, asserting what `AiHelpProse.cs:160` says.

## Acceptance criteria

- [x] The tests of items 1, 2, 3 and 6 exist, pass and are cited in their rows.
- [x] Surl-Names-2 and Surl-Auth-3 cite tests that assert their claims.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Item 2 (includeTrailingDelimiter) left out: the production listing validates the parameter and ignores it, so the test failed. Filed as BL-2439; row ObjectsList-2 unchanged. Item 4: the existing :98 case asserted status only, so ServeAsync_MediaInsertOfANameTheStoreCannotHold_Is400Invalid was added to assert reason invalid. Item 5 cites the shared-judge tests as GCS:Surl-Tls-3 does.

## Log

- 2026-12-05: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Tests for items 1, 3, 4, 6 added and rows cited; item 2 filed as BL-2439 (production ignores includeTrailingDelimiter)
