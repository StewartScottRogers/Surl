---
id: BL-2347
title: Add read-only file to the glossary
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2320]
touches: [Documentation/Wiki/Glossary.md]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2347 — Add read-only file to the glossary

## Goal

The glossary defines "read-only file" as ADR-0198 decides it.

## Context

ADR-0198 decision 1. Write it as intent until BL-2321 and BL-2322 are Done.

## Acceptance criteria

- [x] `Documentation/Wiki/Glossary.md` has a "read-only file" entry that links ADR-0198 and states the Windows, Linux/macOS and in-memory rules.

## Notes

- Made the one-row edit in the session rather than through `align-and-document`, to save tokens.
- Placed under "Serving", after "content store". Written as intent: no `IsReadOnlyFile` or `SetFileReadOnly` exists in any `.cs` file yet.
- No `.cs` or project file changed, so the `verify` skill was not needed (docs pipeline).

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. The glossary defines read-only file as ADR-0198 decides it, written as intent.
