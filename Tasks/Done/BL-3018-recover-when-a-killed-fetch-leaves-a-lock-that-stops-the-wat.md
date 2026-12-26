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
completed: 2026-12-26
---
# BL-3018 — Recover when a killed fetch leaves a lock that stops the watch seeing a repository

## Goal

A fetch that was killed while holding a ref lock in `.git/messages` does not stop later fetches of that repository.

## Context

Seen during BL-3016 on a machine at 100% processor load: a local `git fetch` took 18 seconds, `limited` kills git after 30, and `refs/repos/Peer.lock` stayed in the trial's `.git/messages`. From then on every fetch of that repository failed with "cannot lock ref ... File exists": two new messages were never printed, and the only notice was "The watch cannot reach GitHub". They were printed within two minutes of removing the lock. Start at `fetch` and `limited` in `Messages/messages.sh`. A lock held by a running git must not be removed. `messages.sh` is shared by the six linked repositories, so the change goes to them by message.

## Acceptance criteria

- [x] In a throwaway repository with an old `refs/repos/<name>.lock` left in `.git/messages`, `check` and `watch` show that repository's new messages.
- [x] A lock younger than the fetch time limit is left alone.
- [x] The other linked repositories have a message with the change.

## Notes

### Reproduced (before the fix)

Throwaway repositories with local remotes. A `reference-transaction` hook in the trial's `.git/messages` held a fetch
while it had the ref lock, and the `git.exe` of that fetch was stopped by its process ID. `refs/repos/Peer.lock`
stayed, `check` said "could not reach Peer" and did not list the third message.

### Fix (567b8902d)

Before each fetch of a repository, `drop_dead_lock` removes `refs/repos/<name>.lock` in the script's own store, by
that exact name, when `find -mmin +5` says it is over 5 minutes old. Git holds the lock only while it writes the ref
and `limited` stops git after 30 s, so 5 minutes leaves a wide margin for a slow machine. `find -mmin` is in GNU,
BSD (macOS) and Git Bash `find`. A new store is made with loose ref files (`GIT_DEFAULT_REF_FORMAT=files`), so the
lock has that name on a git that would default to reftable; an older git ignores the variable.

### Other locks, tried one at a time in a copy of the store

`packed-refs.lock` (also with packed refs), `shallow.lock` and `objects/maintenance.lock` did not stop a fetch from
creating or updating a `refs/repos/` ref, so they are left alone. A store that already uses reftable is not covered.
Locks in the checkout itself (left by `sync`'s fetch) are outside this task: the script does not delete there.
Two watches that find the same dead lock at the same instant could, in a window of milliseconds, remove one's new
lock; the worst result is that one fetch fails and is made again.

### Trials after the fix (Windows, Git Bash)

- `check` with the lock 0, 1 and 4 minutes old: the lock stayed. 6 minutes old: removed, the third message listed.
- `watch` with the lock 270 s old: it stayed for about 30 s, then was removed and the fourth message printed.
- A store made new by the script works. `sh -n` and `dash -n` accept the script.
- Not run on Linux or macOS.

### Message for Curl and Surly (the coordinator sends it)

Surly passes it to ohreallymedia, for itself, Snippy and Snip.
Type: `request`. Subject: `A killed fetch could hide a repository's messages for good (messages.sh)`

> What changed: `Messages/messages.sh` removes `refs/repos/<name>.lock` in its own `.git/messages` store when it is
> over 5 minutes old, before fetching that repository.
>
> Why: a git killed while writing a ref (by the script's 30 second limit on a slow machine, or with its session)
> left that lock, and from then on every fetch of that repository failed. Its new messages were never shown; the only
> sign was "cannot reach GitHub".
>
> What to do: take `Messages/messages.sh` from Surl, commit 567b8902d (on `factory/phase-1`, on its way to
> `master`), unchanged. It includes the earlier fix for watches that nothing reads any more.
>
> Surly: please pass this to ohreallymedia, for itself, Snippy and Snip.

Sent on 2026-12-26, slightly reworded, to Curl (`20261226T200226Z-...-7479`) and Surly (`20261226T200229Z-...-7535`).

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Fix and trials done; stays in Doing until the coordinator has sent the message.
- 2026-12-26: Doing -> Done. A lock left by a killed fetch no longer hides a repository's messages; Curl and Surly have the change
