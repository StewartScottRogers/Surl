---
id: BL-2837
title: Listen on a Windows named pipe in Surl.Networking (ADR-0217)
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2836]
touches: [Foundation/Surl.Networking.UnitLibrary/NamedPipeBindRules.cs, Foundation/Surl.Networking.UnitLibrary/NamedPipeConnectionListener.cs, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2837 — Listen on a Windows named pipe in Surl.Networking (ADR-0217)

## Goal

NamedPipeBindRules (takes isWindows) and NamedPipeConnectionListener serve one listen URL on a pipe: FirstPipeInstance, CurrentUserOnly, reject remote clients, one waiting instance, seedable * name (ADR-0217 decisions 2, 4, 5, 6, 8).

## Context

Decided by ADR-0217 (Documentation/Planning/Decisions/ADR-0217-surl-listens-on-a-windows-named-pipe.md); source: Surly bug report item 8. Model: the --unix-socket code (ADR-0094).

## Acceptance criteria

- [x] Off Windows the bind fails BindFailed with NamedPipeUnsupported (fast tests on all platforms); a name in use is AddressInUse; only Surl.Networking constructs NamedPipeServerStream; coverage and complexity gates hold.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Criterion ticked after measuring coverage; added the 20-instances test.
- 2026-12-12: Doing -> Done. Already built by BL-2693; coverage measured 100/100; added 20 side-by-side chosen-name pipes test
