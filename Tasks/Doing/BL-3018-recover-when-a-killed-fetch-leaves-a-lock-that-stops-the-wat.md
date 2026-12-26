---
id: BL-3018
title: Recover when a killed fetch leaves a lock that stops the watch seeing a repository
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Messages/messages.sh]
requirement: none
created: 2026-12-26
completed:
---
# BL-3018 — Recover when a killed fetch leaves a lock that stops the watch seeing a repository

## Goal

A fetch that was killed while holding a ref lock in `.git/messages` does not stop later fetches of that repository.

## Context

Seen during BL-3016 on a machine at 100% processor load: a local `git fetch` took 18 seconds, `limited` kills git after 30, and `refs/repos/Peer.lock` stayed in the trial's `.git/messages`. From then on every fetch of that repository failed with "cannot lock ref ... File exists": two new messages were never printed, and the only notice was "The watch cannot reach GitHub". They were printed within two minutes of removing the lock. Start at `fetch` and `limited` in `Messages/messages.sh`. A lock held by a running git must not be removed. `messages.sh` is shared by the six linked repositories, so the change goes to them by message.

## Acceptance criteria

- [ ] In a throwaway repository with an old `refs/repos/<name>.lock` left in `.git/messages`, `check` and `watch` show that repository's new messages.
- [ ] A lock younger than the fetch time limit is left alone.
- [ ] The other linked repositories have a message with the change.

## Notes

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
