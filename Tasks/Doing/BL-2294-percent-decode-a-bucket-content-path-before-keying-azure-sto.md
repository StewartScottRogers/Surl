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
completed:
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

- [ ] A `Surl.Extended.Protocol.AzureStorage.UnitTests` test with a bucket whose content path is `/nothing/my%20photos` shows a stored blob's user metadata answered on a later read.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
