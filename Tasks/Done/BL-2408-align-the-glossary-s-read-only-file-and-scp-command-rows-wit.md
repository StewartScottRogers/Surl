---
id: BL-2408
title: Align the glossary's read-only file and SCP command rows with the built code
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Wiki/Glossary.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2408 — Align the glossary's read-only file and SCP command rows with the built code

## Goal

Two rows of `Documentation/Wiki/Glossary.md` say what the code no longer does.

## Context

Found by the 2026-12-05 align-and-document audit. Docs only; no behaviour change.

1. `Documentation/Wiki/Glossary.md:49`, row "read-only file": "As decided, not yet built
   (BL-2321, BL-2322)" and Name in code "Not yet; ADR-0198 names ...". The code exists:
   `Foundation/Surl.Content.UnitLibrary/IContentFileSystem.cs` has `IsReadOnlyFile` and
   `SetFileReadOnly` (used at `ContentStore.UploadStaging.cs:25,33,48,59`), and
   `ContentStore.IsReadOnlyFile(ContentPathMapping)` is at `ContentStore.UploadStaging.cs:20`;
   `ContentStore.SetFileReadOnlyForTheTest` is at `ContentStore.Control.cs:182`. Commits
   31d642bc1, 8a202167d. Rewrite the row as built, read against those files (and the
   per-protocol refusals if the row names any).
2. `Documentation/Wiki/Glossary.md:174`, row "SCP command": "any other command, `-r`
   included, is `CHANNEL_FAILURE`" and sink mode "receives one file". The code serves
   `scp -r -t` (ADR-0199, commit 92a8769e2): `SshScpCommand.cs:15-16` has `IsRecursive`,
   `ScpUploadHandler.cs:65` branches on it, `ScpUploadHandler.Recursive.cs` receives a tree.
   Only `-r` with `-f` is refused (`SshScpCommand.cs:96-98`, "-r is not served"). Correct
   the row and its `Name in code` if needed.

## Acceptance criteria

- [x] Row "read-only file" states the behaviour as built and names the real members.
- [x] Row "SCP command" says `-r` with `-t` receives a tree and only `-r` with `-f` is refused.
- [x] Each changed sentence was checked against the file:line above; no other row is edited.
- [x] No `.cs` file changed, so no build is needed beyond `git diff --stat` showing only the glossary.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Glossary read-only file and SCP command rows now match the built code
