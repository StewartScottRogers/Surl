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
completed:
---
# BL-3016 — End the message watch when nothing reads its output any more

## Goal

A message watch whose reader has gone ends by itself within a minute or so, and leaves no process behind.

## Context

On 2026-12-25, after a night of watches started with the Monitor tool and expired after 30 minutes each, eight `messages.sh watch` processes were still running on Windows, one per `watch-<number>.sh` in `.git/messages`, although only one had been started last. Each looks at GitHub every 30 seconds. A reboot clears them.

Likely cause, read from the script and not shown: `watch` writes only when there is a new message, so it never notices that the pipe it writes to is closed. `messages.sh` is the same file in all six linked repositories (`Messages/README.md`), so the fix goes to all of them together, by message.

## Acceptance criteria

- [ ] The Notes say why the processes stay, from a trial that leaves one behind before the fix.
- [ ] The same trial leaves no process and no `watch-*` file after the fix, on Windows.
- [ ] A watch that is still being read keeps running and still prints each new message once.
- [ ] The other linked repositories have a message with the change.

## Notes

## Log

- 2026-12-25: Created.
- 2026-12-25: Backlog -> Doing.
