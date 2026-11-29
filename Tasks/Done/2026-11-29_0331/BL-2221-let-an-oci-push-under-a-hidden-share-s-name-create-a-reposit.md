---
id: BL-2221
title: Let an OCI push under a hidden share's name create a repository as under a missing name
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitLibrary, Protocols/FileTransfer/Surl.Extended.Protocol.OciRegistry.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2221 — Let an OCI push under a hidden share's name create a repository as under a missing name

## Goal

An OCI push under the name of a share the caller may not see is answered as a push under a name that is not there.

## Context

ADR-0194: to a caller who may not read a share, its name is an ordinary root name. `OciRepositoryCreation.CreateFolder`
still answers `404 NAME_UNKNOWN` when the first segment names any configured share, whoever asks, while the same
push to a missing name creates the repository (`202`), so one push reveals the share
(`OciRepositoryCreationTests` pins the `404`). The check also stops a permitted caller creating a share's own
missing directory: keep that. Update the type's remarks, the project `CLAUDE.md` and ADR-0115 where they state the
`404`. `OciRepository` also keys no verified digest under a share's name. Found reviewing BL-2137; read from the
source, not run.

## Acceptance criteria

- [x] A `Surl.Extended.Protocol.OciRegistry.UnitTests` test shows a denied caller's blob upload under a hidden share's name and under a missing name get the same answer.
- [x] A test shows the share's own content is unchanged by it.
- [x] A test shows a caller who may write the share, whose own directory is missing, does not create that directory by pushing.

## Notes

- `OciRepositoryCreation` refuses with `404 NAME_UNKNOWN` only when the share named by the first segment is one the
  caller may read (`IsVisibleTo` and `AccessFor`). A read-only caller of a share whose directory is missing still gets
  that `404`, as before. Decision recorded in ADR-0115 Amendment 3.
- `OciRepository.IndexKeyOf` keeps returning null for any share name: a denied caller's files are under
  `.surl/hidden-share-names`, not at the key's path. The remaining difference is filed as BL-2257.
- Conformance stage skipped: upstream curl has no `oci` (ADR-0083), so there is nothing to measure.
- Tests: `OciRepositoryCreationTests`; the three `UnderAHiddenSharesName` tests failed with `404` before the fix. Fast
  suite green after it (31320 passed, 3 skipped), build and format check clean.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An OCI push under the name of a share the caller may not read creates a repository as under a missing name; a readable share's missing directory is still never created
