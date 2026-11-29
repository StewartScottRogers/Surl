---
id: BL-2137
title: Stop an upload to the bare name of a hidden share revealing that the share exists
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Content.UnitLibrary, Foundation/Surl.Content.UnitTests, Documentation/Planning/Decisions, Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2137 — Stop an upload to the bare name of a hidden share revealing that the share exists

## Goal

An upload to the bare name of a share the caller may not read ends the same way as an upload to a name that does not exist.

## Context

Noticed from reading the source while working BL-2133 on 2026-11-28; not run, so write the failing test first.
ADR-0102 decision 2.3: a share the caller may not read is answered as a path that does not exist, and a peer cannot
learn that it exists. `ContentStore.Map` answers such a share `ContentPathMapping.AnsweredAsAbsent` over
`<root>/<share>`, and `ContentStore.UploadOpeningResult` then answers `NotPermitted` for it, where a missing
top-level name under `--allow-uploads` is opened. So `PUT /team` appears to get `403` while `PUT /nothing` gets
`201`. Paths below the share appear to end like missing paths unless the root holds a folder of the same name. The
share shadows the root entry of its name, so the fix needs a decision on what both uploads get: record it in an ADR
("Decided by Claude under Stewart's delegation"). Check every caller of the upload opening and the content store's
other writes (create folder, rename) for the same difference.

## Acceptance criteria

- [x] A `Surl.Content.UnitTests` test shows that, with uploads allowed, an upload to the bare name of a share the caller may not read and an upload to a missing top-level name give the same result.
- [x] A test shows the same, or a recorded reason why not, for creating a folder and for renaming onto that name.
- [x] A test shows the share's own content is unchanged by any of those writes.
- [x] An ADR records what both writes get and why.

## Notes

- Decided (ADR-0194): to a denied caller the share's name is a root name like any other, kept in
  `<root>/.surl/hidden-share-names`. Both writes succeed and read back, so neither the write nor a later read
  tells the name apart. Refusing both, accepting and dropping, and showing the root's shadowed entry were weighed
  and rejected (the ADR says why).
- Tests: `ContentStoreTests.HiddenShareNames.cs` (seen failing before the change). One existing expectation
  changed: a folder create below a hidden name is now `NoSuchDirectory`, as below a missing name.
- Callers checked: the upload, upload-session, folder-create and rename paths in Content; the servers' uses of
  `ContentStore.Shares` (OCI repository creation and the three object index keys still differ: BL-2221, BL-2219,
  BL-2222, BL-2223). Also filed: BL-2220 (differently cased name on disk), BL-2224 (root last write time on disk).
- `touches` widened: `Documentation/Planning/Decisions` for the ADR; `Application/Surl.Cli.UnitLibrary` and its
  tests because the manual and AI help said `.surl` is never served. No task in `Doing` named any of them.
- Planned in the session (no `protocol-architect` run); reviewed by `code-reviewer`. No upstream curl
  measurement: no server gains or changes a reply. An end-to-end run of `surl` against curl was not done.
- Earlier work: no `factory/BL-2137-*` branch or commit with code; `git stash list` was denied in this run, so
  stashes were not looked at.
- Verify: build and format clean, fast tests 31225 passed, 3 skipped; Content `Integration` tests 24 passed,
  8 skipped (before the manual text change, which touches no integration code); `Measure-CodeQuality.ps1 -Library
  Surl.Content.UnitLibrary` reports 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Backlog. returned by the shift starting 20261128-144748: it was in Doing but no stopped lane held it; look for its work in 'git stash list' and in factory/BL-2137-* branches before redoing it
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. To a caller denied a share, its name now reads and writes as a missing root name does, kept apart from the share (ADR-0194)
