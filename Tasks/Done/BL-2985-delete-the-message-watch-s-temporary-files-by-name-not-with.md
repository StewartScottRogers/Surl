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
completed: 2026-12-24
---
# BL-2985 — Delete the message watch's temporary files by name, not with a wildcard

## Goal

`Messages/messages.sh` deletes only files it names, and Surly and Curl are asked to make the same change.

## Context

Stewart, 2026-12-24: no deleting with a wildcard; list the items to be removed so that the delete can be judged safe (`CLAUDE.md`, "Things to never do"). `watch` clears its own leftovers with `rm -f "$store"/watch-$$.*`. The files it makes are `watch-$$.sh`, `watch-$$.shown` and, for a moment, `watch-$$.new`. `messages.sh` is the same file in every repository (`Messages/README.md`), so the others have to change with it.

## Acceptance criteria

- [x] `messages.sh` names each file it deletes, and no delete in it uses a wildcard.
- [x] A watch clears its own three leftovers, leaves another watch's files alone, and still prints a waiting message.
- [x] Surly and Curl have a `request` message with the exact change.

## Notes

Tried in throwaway repositories: a new watch cleared its own three leftovers, left another watch's files alone and printed a waiting message. Surly and Curl were asked on 2026-12-24 (20261224T130741Z and 20261224T130826Z), and Surly to pass it on to ohreallymedia. Fast suite: 106 projects, 40,473 passed, 0 failed, 12 skipped.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. messages.sh names every file it deletes, and Surly and Curl have been asked to do the same
