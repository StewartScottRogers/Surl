---
id: BL-2223
title: Keep the metadata of an Azure blob a denied caller stores under a hidden share's name
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2219]
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.AzureStorage.UnitTests]
requirement: none
created: 2026-11-28
completed:
---
# BL-2223 — Keep the metadata of an Azure blob a denied caller stores under a hidden share's name

## Goal

A denied caller's Azure blob under a hidden share's name keeps its metadata as one under a root name does.

## Context

ADR-0194. `AzureIndexKey.Of` gives no key whenever the first segment names a share, whoever asks, so that caller's
user metadata is not kept, which tells the name apart from a missing one. Check every use of the null key for a
status that differs too. BL-2219 settles how Content tells S3 apart; use the same. Found reviewing BL-2137; read
from the source, not run.

## Acceptance criteria

- [ ] A `Surl.Extended.Protocol.AzureStorage.UnitTests` test shows a denied caller's blob metadata under a hidden share's name is answered as under a root name.
- [ ] A test shows the metadata of the share's own blob at the same key is unchanged by it.

## Notes

## Log

- 2026-11-28: Created.
- 2026-12-02: Backlog -> Doing.
