---
id: BL-2836
title: Add the named pipe contract types to Surl.Protocol.Abstractions (ADR-0217)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2692]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/NamedPipeAddress.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/NamedPipePeer.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ListenUrl.cs, Foundation/Surl.Protocol.Abstractions.UnitLibrary/ListenerBindFailure.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2836 — Add the named pipe contract types to Surl.Protocol.Abstractions (ADR-0217)

## Goal

NamedPipeAddress, ListenUrl.NamedPipe, NamedPipePeer and the ListenerBindFailure members NamedPipeUnsupported and NamedPipeNameInvalid exist (ADR-0217 decisions 1, 4, 7, 10).

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] NamedPipeAddress validates the name (1-256 chars, no backslash after an optional \\.\pipe\ prefix, no slash, no control character; * allowed as the chosen-name request); NamedPipePeer.ToString() is npipe:<name>; the types are covered 100% by fast tests on every platform.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Named pipe contract types added to Surl.Protocol.Abstractions (ADR-0217); Abstractions measured 100% line and branch, max complexity 9
