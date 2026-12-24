---
id: BL-2985
title: Delete the message watch's temporary files by name, not with a wildcard
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Messages/messages.sh]
requirement: none
created: 2026-12-24
completed:
---
# BL-2985 — Delete the message watch's temporary files by name, not with a wildcard

## Goal

`Messages/messages.sh` deletes only files it names, and Surly and Curl are asked to make the same change.

## Context

Stewart, 2026-12-24: no deleting with a wildcard; list the items to be removed so that the delete can be judged safe (`CLAUDE.md`, "Things to never do"). `watch` clears its own leftovers with `rm -f "$store"/watch-$$.*`. The files it makes are `watch-$$.sh`, `watch-$$.shown` and, for a moment, `watch-$$.new`. `messages.sh` is the same file in every repository (`Messages/README.md`), so the others have to change with it.

## Acceptance criteria

- [ ] `messages.sh` names each file it deletes, and no delete in it uses a wildcard.
- [ ] A watch clears its own three leftovers, leaves another watch's files alone, and still prints a waiting message.
- [ ] Surly and Curl have a `request` message with the exact change.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
