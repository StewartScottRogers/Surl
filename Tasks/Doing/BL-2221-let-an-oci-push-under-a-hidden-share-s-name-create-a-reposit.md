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
completed:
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

- [ ] A `Surl.Extended.Protocol.OciRegistry.UnitTests` test shows a denied caller's blob upload under a hidden share's name and under a missing name get the same answer.
- [ ] A test shows the share's own content is unchanged by it.
- [ ] A test shows a caller who may write the share, whose own directory is missing, does not create that directory by pushing.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
