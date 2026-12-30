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
completed:
---
# BL-3089 — Serve Encrypted Client Hello from a configured ECH key

## Goal

`surl` serves Encrypted Client Hello from a configured key, so `curl --ech hard` succeeds.

## Context

`curl --ech hard --ech ecl:<config>` over `https` exits 101 (`ECH required`); `--ech grease` works. The static pinned
build has ECH. Hand-built, in `Cryptography/` and the hand-built TLS 1.3. Too large for one run: split it with
`task-planner` before claiming.

## Acceptance criteria

- [ ] The task is split into parts that each fit one run, and this one is closed with `close-split` when they are done.

## Notes

## Log

- 2026-12-30: Created.
