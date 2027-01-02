---
id: BL-3090
title: Answer SFTP statvfs, links and ownership, and SITE CHMOD, without exposing the host
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: []
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3090 — Answer SFTP statvfs, links and ownership, and SITE CHMOD, without exposing the host

## Goal

Upstream curl's SFTP `statvfs`, `ln`, `symlink`, `chown`, `chgrp` and FTP `SITE CHMOD` succeed against `surl`.

## Context

All exit 21 (`Operation not supported`). ADR-0054 records the refusals, which conflicts with the rule that no ADR leaves
a feature out. Meet its reasons with store-level figures and an off-by-default option, never host sizes or host links.
Too large for one run: split it with `task-planner` before claiming.

## Acceptance criteria

- [x] The task is split into parts that each fit one run, and this one is closed with `close-split` when they are done.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Deferred. Split into BL-3108, BL-3109, BL-3110, BL-3111, BL-3112, BL-3113, BL-3114, BL-3115, BL-3116, BL-3117, BL-3118; close with close-split when all are Done.
- 2026-12-31: Deferred -> Done. Closed by its parts, all Done: BL-3108, BL-3109, BL-3110, BL-3111, BL-3112, BL-3113, BL-3114, BL-3115, BL-3116, BL-3117, BL-3118
