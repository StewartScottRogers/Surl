---
id: BL-2104
title: Add a dated note to ADR-0158 decision 6 on what a host can do to a directory or zones loaded from --directory
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2076]
touches: [Documentation/Planning/Decisions/ADR-0158-how-the-redis-keyspace-the-ldap-directory-and-the-dns-zones-are-seeded-reset-snapshotted-restored-and-observed.md]
requirement: FR-061
created: 2026-11-28
completed: 2026-11-29
---
# BL-2104 — Add a dated note to ADR-0158 decision 6 on what a host can do to a directory or zones loaded from --directory

## Goal

A reader of ADR-0158 learns from a dated note whether a test can reset, snapshot and restore a `--directory`-loaded LDAP directory or DNS zones through `Surl.Api`, `surl-mcp` and the control endpoint. No behaviour changes.

## Context

Found while working BL-2090 (checked by reading the code on 2026-11-28). ADR-0158 decision 6 says reset, snapshot and
restore are allowed on a directory and zones loaded from `--directory`, and its "Alternatives considered" rejects
refusing the reset because it "would leave a test that mounts a directory with no way to reset an LDAP or DNS
stand-in". In the code:

- Only `ComposedStores.ResetAsync(StoreKind, ...)` and `TakeSnapshotAsync(StoreKind, ...)`
  (`Application/Surl.Composition.UnitLibrary/ComposedStores.cs`) act on one store, and no host calls them.
- `SurlServer.ResetAsync` and `TakeSnapshotAsync` (`Application/Surl.Api/SurlServer.cs`), `surl-mcp`'s
  `ResetServerTool` (which calls `SurlServer.ResetAsync`) and `ComposedControlTarget.ResetAsync` and its snapshot do
  the whole-instance operation only.
- That operation walks the stores in order, the content store first, and stops with a `ComposedStoreException` when
  the content store is on disk, so with `--directory` a host reaches neither the directory nor the zones, and has no
  snapshot to restore.

BL-2076 decides whether the three hosts gain a one-store reset, snapshot and restore or FR-061 stops claiming it, and
files the code tasks if they are to be built. It leaves ADR-0158 out of its acceptance criteria. This task does not
decide that again: it records BL-2076's outcome where ADR-0158's reader looks. If BL-2076 has already added a note to
ADR-0158 that states all of the criteria below, tick them against that note and add nothing.

Stand-in: the note says what a test can and cannot reset on a mounted directory; this task changes no store, event,
seed, reset or fault.

## Acceptance criteria

- [x] ADR-0158 has an amendment, dated the day it is written, marked "Decided by Claude under Stewart's delegation", naming this task and linking the ADR in which BL-2076 recorded its decision.
- [x] The amendment says, for `Surl.Api`, `surl-mcp` and the control endpoint, whether each can reset, snapshot and restore the directory and the zones of a server given `--directory`, as the code is on that day, with anything BL-2076 decided to build and not yet built written as intent with its task IDs.
- [x] Decision 6 and the "Alternatives considered" bullet about treating a `--directory` copy as a disk store each point to the amendment.
- [x] The diff changes no file but ADR-0158 (and this task's own), and rewrites none of the original sentences.

## Notes

- Added Amendment 6 to ADR-0158, plus a header "Amended" line and the two pointers; no original sentence rewritten.
  The outcome recorded is ADR-0195's. As the code is on 2026-11-29, none of the three hosts can reset, snapshot or
  restore the directory or zones of a `--directory` server: the content store, first in the order, refuses.
- Read from source (`ComposedStores`, `ComposedControlTarget`, `ControlStoreRequests`, `SurlServer`,
  `ResetServerTool`, `ContentStore.Control.cs`), not run against `--directory`; no code changed. BL-2291 was in
  `Doing` on another lane and not in this checkout; it adds no host member, so the host table does not depend on it.
- Written in the session rather than by `align-and-document`: one ADR, already read. No `.cs` or project file
  changed; `dotnet build` was clean and the fast tests passed on 2026-11-29.
- Filed BL-2294 (separate board commit, outside this task's diff): ID renumbering broke the ID ranges in ADR-0124,
  ADR-0167, ADR-0195, the decisions README and BL-2290.

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. ADR-0158 Amendment 6 says no host can yet reset, snapshot or restore a --directory-loaded directory or zones, and what ADR-0195 is to build
