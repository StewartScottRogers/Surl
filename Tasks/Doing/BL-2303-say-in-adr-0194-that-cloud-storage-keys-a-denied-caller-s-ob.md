---
id: BL-2303
title: Say in ADR-0194 that Cloud Storage keys a denied caller's object metadata under a hidden share's name
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2222]
touches: []
requirement: none
created: 2026-11-29
completed:
---
# BL-2303 — Say in ADR-0194 that Cloud Storage keys a denied caller's object metadata under a hidden share's name

## Goal

ADR-0194 says Cloud Storage keys a denied caller's object metadata under a hidden share's name as under a root name.

## Context

BL-2222 changed GcsIndexKey to ask ContentStore.ObjectMetadataKeyFor; ADR-0194 Amendment 1 should record it. See the GoogleCloudStorage CLAUDE.md.

## Acceptance criteria

- [ ] ADR-0194 has an amendment naming the hidden-share key rule, checkable by reading the ADR.

## Notes

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
