---
id: BL-2294
title: Percent-decode a --bucket content path before keying Azure Storage object metadata
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests]
requirement: none
created: 2026-11-29
completed: 2026-11-29
---
# BL-2294 — Percent-decode a --bucket content path before keying Azure Storage object metadata

## Goal

An Azure blob in a `--bucket` container whose content path needs percent-encoding keeps its metadata and is read back.

## Context

`--bucket` holds its content path percent-encoded (`ContentShareComposition.ComposeBucket` in
`Surl.Composition`), but `AzureIndexKey.Of` keys with `ContentPath.Trim('/')` as it is, so the key of a file under
`my photos` names `my%20photos`. S3 had the same expression and answered such an object as missing; fixed in
`S3IndexKey.DecodedFolder` (BL-2219, ADR-0194 Amendment 1 point 5). Read from the source, not run for Azure.

## Acceptance criteria

- [x] A `Surl.Extended.Protocol.AzureStorage.UnitTests` test with a bucket whose content path is `/nothing/my%20photos` shows a stored blob's user metadata answered on a later read.

## Notes

- Test `AzurePutBlobTests.ServeAsync_PutBlobBehindAPercentEncodedContentPath_AnswersItsUserMetadataOnALaterRead`
  failed before the fix: Put Blob answered `201`, then `HEAD` answered `404 BlobNotFound`.
- Fix: `AzureIndexKey.Of` percent-decodes the content path, as `S3IndexKey.DecodedFolder` does. No new ADR:
  ADR-0194 Amendment 1 point 5 records the same rule.
- The `feature` pipeline's stages were run in this session without subagents: the change is one expression.
- Cloud Storage has the same expression in `GcsIndexKey`, already filed as BL-2295.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An Azure blob behind a percent-encoded --bucket content path keeps its metadata and is read back
