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
completed: 2026-12-02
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

- [x] A `Surl.Extended.Protocol.AzureStorage.UnitTests` test shows a denied caller's blob metadata under a hidden share's name is answered as under a root name.
- [x] A test shows the metadata of the share's own blob at the same key is unchanged by it.

## Notes

- Evidence, in `AzureIndexKeyTests`: `ServeAsync_GetBlobPropertiesOfADeniedCallersPutUnderAHiddenSharesName_EchoesItsMetadataAsUnderARootName` and `ServeAsync_ADeniedCallersPutUnderAHiddenSharesName_LeavesTheSharesBlobAtTheKeyUnchanged`.
- `AzureIndexKey.Of`/`OfRaw` now take the `ContentCaller` and key through `ContentStore.ObjectMetadataKeyFor` (as S3, ADR-0194 Amendment 1); the caller is threaded to every use of the key (Put Blob, Put Block List, Get Block List, Delete, List Blobs, Path Create/Update/Rename/SetProperties/List). Every use of the null key was checked: no status differs by it.
- `touches` unchanged apart from docs: ADR-0194 and the library CLAUDE.md say Azure now keys it.
- Gates: build 0 warnings, fast tests all green, format clean. Conformance n/a: `az` is an extended server (ADR-0083).

## Log

- 2026-11-28: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Azure blob metadata a denied caller stores under a hidden share's name is kept as under a root name
