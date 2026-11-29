---
id: BL-2219
title: Keep the object metadata of an object a denied caller stores under a hidden share's name in S3
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.S3.UnitTests, Documentation/Planning/Decisions/ADR-0194-to-a-caller-who-may-not-read-a-share-its-name-is-an-ordinary-root-name-kept-apart.md, Documentation/Planning/Decisions/ADR-0108-how-the-s3-server-answers-s3.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-11-28
completed: 2026-11-29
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

- [x] A `Surl.Extended.Protocol.S3.UnitTests` test shows a denied caller's `PutObject` with `x-amz-meta-*` under a hidden share's name is echoed by `HeadObject` as under a root name.
- [x] A test shows the metadata of the share's own object at the same key is unchanged by it.

## Notes

- Evidence, in `S3IndexKeyTests`: `ServeAsync_HeadObjectOfADeniedCallersPutUnderAHiddenSharesName_EchoesItsMetadataAsUnderARootName`
  and `ServeAsync_ADeniedCallersPutUnderAHiddenSharesName_LeavesTheSharesObjectAtTheKeyUnchanged`.
- Decision (ADR-0194 Amendment 1): `ContentStore.ObjectMetadataKeyFor(path, caller)` gives the key; under a hidden
  share's name it is `.surl/hidden-share-names/<path>`, so it collides with neither a share file (no key) nor the
  shadowed root entry. `IsValidKey` still refuses it, so no client-named path reaches it. BL-2222 and BL-2223 call
  the same method.
- `touches` grew by the two ADRs and the decisions index; no task in Doing named them.
- Review found that a `--bucket` content path is held percent-encoded: keyed as held, a denied caller's bucket under
  a path such as `/team/my photos` would have answered `NoSuchKey`. `S3IndexKey` now decodes it (this also fixes the
  same fault for root paths). Azure Storage and Cloud Storage: BL-2294, BL-2295.
- Conformance stage not applicable: `s3` is an extended server (ADR-0083) and upstream curl has no `s3`. No command
  line change, so no `--aihelp` change.
- Gates: `dotnet build` 0 warnings; `dotnet format --verify-no-changes` clean; fast tests 31583 passed, 0 failed;
  Content and S3 libraries 100% line and branch, 0 failing members (measured before the one-line `S3IndexKey`
  decode fix, whose two branches the tests cover).

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. S3 keeps the metadata and folder objects a denied caller stores under a hidden share's name, apart from the share's and the root's
