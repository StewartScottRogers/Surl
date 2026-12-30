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
completed:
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

- [ ] A failing `read-tree` returns a failure before anything is committed or pushed.
- [ ] `sh -n Messages/messages.sh` passes and `sh Messages/messages.sh check` still works.
- [ ] The linked repositories are sent the fix.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
