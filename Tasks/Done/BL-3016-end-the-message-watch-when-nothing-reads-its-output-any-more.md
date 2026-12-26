---
id: BL-3016
title: End the message watch when nothing reads its output any more
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Messages/messages.sh]
requirement: none
created: 2026-12-25
completed: 2026-12-26
---
# BL-3016 — End the message watch when nothing reads its output any more

## Goal

A message watch whose reader has gone ends by itself within a minute or so, and leaves no process behind.

## Context

On 2026-12-25, after a night of watches started with the Monitor tool and expired after 30 minutes each, eight `messages.sh watch` processes were still running on Windows, one per `watch-<number>.sh` in `.git/messages`, although only one had been started last. Each looks at GitHub every 30 seconds. A reboot clears them.

Likely cause, read from the script and not shown: `watch` writes only when there is a new message, so it never notices that the pipe it writes to is closed. `messages.sh` is the same file in all six linked repositories (`Messages/README.md`), so the fix goes to all of them together, by message.

## Acceptance criteria

- [x] The Notes say why the processes stay, from a trial that leaves one behind before the fix.
- [x] The same trial leaves no process and no `watch-*` file after the fix, on Windows.
- [x] A watch that is still being read keeps running and still prints each new message once.
- [x] The other linked repositories have a message with the change.

## Notes

### Why the processes stay (trial before the fix)

Throwaway repositories in a scratch folder, local remotes. A watch was started with the Monitor tool and then
stopped with TaskStop. The Monitor's shell (MSYS PID 1244671) went; the watch (1245082, its child) went on looping
with its `watch-1245082.*` files. A second one (1249445, shell 1249110) was still alive 6 minutes after the stop.
Two reasons: stopping the Monitor does not reach the watch (likely because MSYS `fork` and `exec` break the Windows
parent chain), and the watch writes only when a message arrives, so it never meets the closed pipe. A failed write
did not end it either: the status of `scan | show` was ignored. On 2026-12-26, 26 of the 29 watch loops running on
this machine had lost their starter.

### Fix (f97e75c6a)

The watch keeps the ID of the process that started it (`MESSAGES_STARTER`, carried through both `exec`s) and ends at
the top of a round once that process has gone. It also ends, with exit 1, when a message cannot be written.
Why the starter and not the pipe: POSIX sh cannot tell that a pipe is closed without writing to it, and every line
written to stdout is a notification. Limits: a starter that is not a process of this shell's own system (PID 1) is
not checked; a reader that goes while the starter lives is noticed only when the next message is written.

### Trials after the fix (Windows, Git Bash)

- Stopped with TaskStop, and separately left to expire: no process and no `watch-*` file.
- Reader closed, starter alive (`watch | true`): exit 1, no `watch-*` file.
- The old orphan of the first trial: once its checkout took the new script, it ran it, ended and removed its files.
- Still read: three messages, each printed once; the later scan did not print the first again. For this run only, the
  trial's copy had the 30 s git limit raised to 600 s: at 100% processor load local fetches took 18 s, and a killed
  one had left a ref lock that hid two messages (BL-3018, not caused by this change).
- A watch killed outright still leaves its files (BL-3017).

### Message for the other repositories (the coordinator sends it)

Type: `request`. Subject: `End message watches that nothing reads any more (messages.sh)`

> What changed: `Messages/messages.sh watch` now ends when the process that started it has gone, or when it cannot
> write a message.
>
> Why: it writes only when a message arrives, so a watch whose Monitor had expired or been stopped never noticed
> and went on looking at GitHub for good. On 2026-12-26, 26 of the 29 watch loops on Stewart's Windows machine had
> lost their starter, each still looking at GitHub every 30 seconds on a machine at 100% processor load.
>
> What to do: take `Messages/messages.sh` from Surl, commit f97e75c6a (on `factory/phase-1`, on its way to
> `master`), unchanged. On Windows, an old watch that has lost its starter ends itself once its checkout has the
> new script.

Sent on 2026-12-26, slightly reworded, to the two repositories Surl is linked to: Curl (`20261226T194902Z-...-2676`) and
Surly (`20261226T194906Z-...-2730`). Surly was asked to pass it to ohreallymedia, for itself, Snippy and Snip.

## Log

- 2026-12-25: Created.
- 2026-12-25: Backlog -> Doing.
- 2026-12-26: Fix f97e75c6a and trials done; stays in Doing until the coordinator has sent the message.
- 2026-12-26: Doing -> Done. A message watch ends by itself once what started it has gone; Curl and Surly have the change
