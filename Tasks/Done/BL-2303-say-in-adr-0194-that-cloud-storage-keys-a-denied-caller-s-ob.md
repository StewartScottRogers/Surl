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
completed: 2026-12-02
---
# BL-2303 — Say in ADR-0194 that Cloud Storage keys a denied caller's object metadata under a hidden share's name

## Goal

ADR-0194 says Cloud Storage keys a denied caller's object metadata under a hidden share's name as under a root name.

## Context

BL-2222 changed GcsIndexKey to ask ContentStore.ObjectMetadataKeyFor; ADR-0194 Amendment 1 should record it. See the GoogleCloudStorage CLAUDE.md.

## Acceptance criteria

- [x] ADR-0194 has an amendment naming the hidden-share key rule, checkable by reading the ADR.

## Notes

Amendment 1 decision 4 of ADR-0194 now names the hidden-share key rule (cherry-picked from the lane-1 branch; the earlier Nats test failures were unrelated to this docs-only change).

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Backlog. Lane 1 could not integrate: fast tests failed twice (Surl.Extended.Protocol.Nats.UnitTests failed; then Surl.Extended.Protocol.Nats.UnitTests: ServeAsync_PubWithoutVerboseMode_IsOnTheBusBeforeALaterConnectionsOneShotReadIsAnswered) after rebasing onto the other lanes' work. The work is on branch factory/BL-2303-lane-1-20261202-082039; start with git cherry-pick --no-commit factory/BL-2303-lane-1-20261202-082039 and fix it.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. ADR-0194 Amendment 1 decision 4 records Cloud Storage's hidden-share object metadata key.
