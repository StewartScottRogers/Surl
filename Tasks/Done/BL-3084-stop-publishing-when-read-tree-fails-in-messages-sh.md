---
id: BL-3084
title: Stop publishing when read-tree fails in messages.sh
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Messages/messages.sh]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3084 — Stop publishing when read-tree fails in messages.sh

## Goal

`messages.sh` publishes nothing when it cannot read the parent tree.

## Context

At `Messages/messages.sh` about line 311, `[ -z "$parent" ] || git -C "$store" read-tree "$parent"` has its result
ignored: the `&&` chain starts on the next line and there is no `set -e`. If `read-tree` fails and later commands
succeed, the commit holds only the new files and every earlier message leaves the branch tip. The script is shared, so
send the linked repositories a message with the fix.

## Acceptance criteria

- [x] A failing `read-tree` returns a failure before anything is committed or pushed.
- [x] `sh -n Messages/messages.sh` passes and `sh Messages/messages.sh check` still works.
- [x] The linked repositories are sent the fix.

## Notes

- Tested in a throwaway repository with a `git` wrapper that fails one command: the old script printed `Sent` and the
  earlier message left the branch tip; the fixed one leaves the remote unchanged for a failing `read-tree`, `ls-tree`,
  `cat-file`, `hash-object`, `update-index`, `write-tree` or `commit-tree`.
- Also checked: the `hash-object` loop that lists the new files and the pipeline in `list()`. A commit that git cannot
  build now returns 4, which `published` reports as such instead of blaming GitHub.
- Sent as `bug` to Curl (`20261230T185852Z-...`, copy to Surly) and to Surly (`20261230T185912Z-...`), which is asked
  to pass it to ohreallymedia.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. messages.sh publishes nothing when git cannot build the commit; the fix was sent to Curl and Surly.
