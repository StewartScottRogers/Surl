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
completed: 2026-12-26
---
# BL-3017 — Remove the files of message watches that were killed outright

## Goal

A starting watch leaves no `watch-<number>.sh` or `.shown` file of a watch that no longer runs.

## Context

A watch removes its own files from `.git/messages` as it ends. One that is killed outright cannot: BL-3016's first trial left `watch-1241330.sh` and `.shown` behind after the Monitor expired, and on 2026-12-26 this repository's `.git/messages` held 75 `watch-*.sh` files. `messages.sh` is shared by the six linked repositories (`Messages/README.md`), so the change goes to them by message. A live watch's files must never be removed.

## Acceptance criteria

- [x] A trial in a throwaway repository shows files of a watch that no longer runs removed when a watch starts.
- [x] The same trial shows the files of a second, running watch kept, and that watch still printing new messages.
- [x] The other linked repositories have a message with the change.

## Notes

### Fix (fe847d399)

A starting watch removes `watch-<digits>.sh`, `.new` and `.shown`, each by its exact name, only when all of these hold:
- the `.shown` file records the watch's "pid space" (`uname -sn`, user ID, the Git Bash installation root, the Linux
  process namespace) and it is the starting watch's own;
- no process has that ID, by `kill -0` and by `/proc` (`runs_here`, which `starter_there` uses too);
- the `.shown` file has not been modified for 10 minutes. A running watch now touches it at the top of each round.

Anything else is kept: a reused process ID, a watch from another shell installation, user, container or computer
(a worktree on the same installation is the same pid space), and every file left by a watch older than this change,
because nothing says which shell it belonged to and such a live watch never touches its files. **So the old files
already in `.git/messages` (75 `.sh` here on 2026-12-26) stay until they are removed by hand.** An old watch that
takes over the new script records its pid space then. A `.sh` without a `.shown` is also kept.

### Trial (Windows, Git Bash, throwaway repository)

`.shown` files aged to 11 minutes (except the fresh one), then a new watch started:

| Watch | Files |
|---|---|
| killed with `kill -9`, recorded here, old | removed (`.sh`, `.shown`, `.new`) |
| running (stopped with `SIGSTOP` so it could not touch), new script | kept; printed the next message |
| running, old script | kept; printed the next message |
| killed, old script (no record) | kept |
| killed less than 10 minutes before | kept |
| dead process ID recorded by another shell | kept |

A running watch's `.shown`, aged by hand, was touched again within a round. `sh -n` and `dash -n` accept the script.
Not run on Linux or macOS.

### Message for Curl and Surly (the coordinator sends it)

Surly passes it on, to ohreallymedia, for itself, Snippy and Snip.
Type: `request`. Subject: `A starting watch removes files of killed watches (messages.sh)`

> What changed: `Messages/messages.sh watch` removes, as it starts, the `watch-<number>.*` files in `.git/messages`
> of watches that were killed outright. It does so only for a watch of the same shell that no longer runs and has
> not touched its files for 10 minutes.
>
> Why: a killed watch cannot remove its own files, and they piled up.
>
> What to do: take `Messages/messages.sh` from Surl, commit fe847d399 (on `factory/phase-1`, on its way to
> `master`), unchanged. It includes the two earlier watch fixes. Files left before this change carry no record of
> their shell and stay; remove them by hand, by name, when no watch of that number runs.
>
> Surly: please pass this to ohreallymedia, for itself, Snippy and Snip.

The third acceptance box stays unticked until the message is sent.

The message went, slightly reworded, to Curl (`20261226T201836Z-...-21176`) and Surly (`20261226T201841Z-...-21256`) on 2026-12-26.

## Log

- 2026-12-26: Created.
- 2026-12-26: Backlog -> Doing.
- 2026-12-26: Fix and trial done; stays in Doing until the coordinator has sent the message.
- 2026-12-26: Doing -> Done. A starting watch removes the files of killed watches that recorded their shell; Curl and Surly have the change
