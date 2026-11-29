---
id: BL-2295
title: Percent-decode a --bucket content path before keying Cloud Storage object metadata
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.GoogleCloudStorage.UnitTests]
requirement: none
created: 2026-11-29
completed:
---
# BL-2295 — Percent-decode a --bucket content path before keying Cloud Storage object metadata

## Goal

A Cloud Storage object in a `--bucket` bucket whose content path needs percent-encoding keeps its metadata and is read back.

## Context

`--bucket` holds its content path percent-encoded (`ContentShareComposition.ComposeBucket` in
`Surl.Composition`), but `GcsIndexKey.Of` keys with `ContentPath.Trim('/')` as it is, so the key of a file under
`my photos` names `my%20photos`. S3 had the same expression and answered such an object as missing; fixed in
`S3IndexKey.DecodedFolder` (BL-2219, ADR-0194 Amendment 1 point 5). Read from the source, not run for Cloud Storage.

## Acceptance criteria

- [ ] A `Surl.Extended.Protocol.GoogleCloudStorage.UnitTests` test with a bucket whose content path is `/nothing/my%20photos` shows a stored object's user metadata answered on a later read.

## Notes

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
