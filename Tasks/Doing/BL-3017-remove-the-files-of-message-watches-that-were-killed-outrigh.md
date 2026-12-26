---
id: BL-3017
title: Remove the files of message watches that were killed outright
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Messages/messages.sh]
requirement: none
created: 2026-12-26
completed:
---
# BL-3017 — Remove the files of message watches that were killed outright

## Goal

A starting watch leaves no `watch-<number>.sh` or `.shown` file of a watch that no longer runs.

## Context

A watch removes its own files from `.git/messages` as it ends. One that is killed outright cannot: BL-3016's first trial left `watch-1241330.sh` and `.shown` behind after the Monitor expired, and on 2026-12-26 this repository's `.git/messages` held 75 `watch-*.sh` files. `messages.sh` is shared by the six linked repositories (`Messages/README.md`), so the change goes to them by message. A live watch's files must never be removed.

## Acceptance criteria

- [ ] A trial in a throwaway repository shows files of a watch that no longer runs removed when a watch starts.
- [ ] The same trial shows the files of a second, running watch kept, and that watch still printing new messages.
- [ ] The other linked repositories have a message with the change.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
