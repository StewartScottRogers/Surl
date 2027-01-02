---
id: BL-3089
title: Serve Encrypted Client Hello from a configured ECH key
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: []
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3089 — Serve Encrypted Client Hello from a configured ECH key

## Goal

`surl` serves Encrypted Client Hello from a configured key, so `curl --ech hard` succeeds.

## Context

`curl --ech hard --ech ecl:<config>` over `https` exits 101 (`ECH required`); `--ech grease` works. The static pinned
build has ECH. Hand-built, in `Cryptography/` and the hand-built TLS 1.3. Too large for one run: split it with
`task-planner` before claiming.

## Acceptance criteria

- [x] The task is split into parts that each fit one run, and this one is closed with `close-split` when they are done.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Deferred. Split into BL-3100, BL-3101, BL-3102, BL-3103, BL-3104, BL-3105, BL-3106, BL-3107; close with close-split when all are Done.
- 2026-12-31: Deferred -> Done. Closed by its parts, all Done: BL-3100, BL-3101, BL-3102, BL-3103, BL-3104, BL-3105, BL-3106, BL-3107
