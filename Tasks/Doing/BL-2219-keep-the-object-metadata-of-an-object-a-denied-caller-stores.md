---
id: BL-2219
title: Keep the object metadata of an object a denied caller stores under a hidden share's name in S3
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2219 — Keep the object metadata of an object a denied caller stores under a hidden share's name in S3

## Goal

An S3 object a denied caller stores under a hidden share's name keeps its user metadata as one under any root name does.

## Context

ADR-0194: to a caller who may not read a share, its name is an ordinary root name kept in
`<root>/.surl/hidden-share-names`. `S3IndexKey.Of` gives no key whenever the first segment names a share, whoever
asks, so that caller's `x-amz-meta-*` fields and `Content-Type` are not echoed, which tells the name apart from a
missing one. The key must never collide with a share's own file. `AzureIndexKey` and `GcsIndexKey` key the same
way (BL-2223, BL-2222). Found while working BL-2137; read from the source, not run.

## Acceptance criteria

- [ ] A `Surl.Extended.Protocol.S3.UnitTests` test shows a denied caller's `PutObject` with `x-amz-meta-*` under a hidden share's name is echoed by `HeadObject` as under a root name.
- [ ] A test shows the metadata of the share's own object at the same key is unchanged by it.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
