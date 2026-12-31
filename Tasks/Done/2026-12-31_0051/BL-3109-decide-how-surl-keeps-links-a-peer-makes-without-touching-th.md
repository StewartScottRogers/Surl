---
id: BL-3109
title: Decide how surl keeps links a peer makes without touching the host
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0242-links-a-peer-makes-are-kept-in-the-content-store.md, Documentation/Planning/Decisions/ADR-0054-how-the-ssh-server-answers-upstream-curls-scp-and-sftp-requests.md, Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md, Documentation/Planning/Decisions/README.md]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3109 — Decide how surl keeps links a peer makes without touching the host

## Goal

ADR-0242 says how curl's SFTP `ln` and `symlink` succeed while no link is ever made on, or read from, the host.

## Context

Part of BL-3090. curl sends `SSH_FXP_SYMLINK` for both (ADR-0054, Context table) and gets `OP_UNSUPPORTED`: a peer-made
link could alias paths the operator's exposure options were set against, and a link's target text could name a host path
(ADR-0006 section 3, ADR-0054 decision 10). Meet both with links held by the content store and an off-by-default option.
`--follow-symlinks` is about host links already on disk and stays as it is.

## Acceptance criteria

- [x] The ADR names the option, says it is off by default and warned, and what `SYMLINK` answers without it.
- [x] It says how a target is checked and kept (virtual paths only), and how loops, dangling links, depth, a count limit and hidden or unreadable shares are answered.
- [x] It says what `STAT`, `LSTAT`, `READLINK`, `READDIR`, `REMOVE`, `RENAME` and a write through a link do, and what HTTP, FTP and SCP see of one.
- [x] It says where links are kept (memory and `--directory`), what reset and snapshot do, and the event each change publishes.
- [x] ADR-0054 and ADR-0006 each gain an amendment pointing to it; it is marked "Decided by Claude under Stewart's delegation" and indexed.
- [x] Anything it decides that BL-3112 and BL-3115 to BL-3118 do not cover is filed as a new task.

## Notes

- Follow-ups filed: BL-3187 (persist), BL-3188 (walks, delete and rename in other protocols), BL-3189 (test access through the hosts).
- ADR-0242: `--allow-peer-links`; links are store records with virtual targets, judged as the caller's own request; SFTP sees the link, other protocols the target. BL-3112's `touches` grew by the files the ADR needs.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. ADR-0242 decides how links a peer makes are kept in the content store; follow-ups BL-3187 to BL-3189
