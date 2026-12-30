---
id: BL-3088
title: Accept a PROXY protocol header on listen URLs behind an option
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: []
requirement: none
created: 2026-12-30
completed:
---
# BL-3088 — Accept a PROXY protocol header on listen URLs behind an option

## Goal

An option makes listeners read a PROXY protocol v1 or v2 header before the protocol starts.

## Context

`curl --haproxy-protocol` and `--haproxy-clientip` fail against `surl` (HTTP `400`, HTTPS exit 35, FTP exit 67, SMTP
exit 55). Only the upstream test-case server reads the header. Off by default, warned, on every listener. Too large for
one run as it stands: split it with `task-planner` before claiming.

## Acceptance criteria

- [ ] The task is split into parts that each fit one run, and this one is closed with `close-split` when they are done.

## Notes

## Log

- 2026-12-30: Created.
