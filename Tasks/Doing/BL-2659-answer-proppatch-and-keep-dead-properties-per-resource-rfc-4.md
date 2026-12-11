---
id: BL-2659
title: Answer PROPPATCH and keep dead properties per resource (RFC 4918 section 9.2)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2657]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2659 — Answer PROPPATCH and keep dead properties per resource (RFC 4918 section 9.2)

## Goal

`PROPPATCH` sets and removes dead properties atomically. `PROPFIND` returns them, and they reset, snapshot and restore as ADR-0213 decides. A live property is refused with `403`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 25. ADR-0213 (BL-2650) decides where dead properties live and how they reset. BL-2657 built the write path.

If BL-2658 is already done, dead properties move and copy with their resource.

Oracle: specification (ADR-0210): RFC 4918 section 9.2, and the examples in 9.2.2; the all-or-nothing rule, with `424 Failed Dependency` for the others when one fails.

## Acceptance criteria

- [ ] A `PROPPATCH` setting two properties answers `207` with `200` for each, and `PROPFIND` then returns them (tests).
- [ ] A `PROPPATCH` that also sets a protected live property answers `403` for it and `424` for the rest, and changes nothing (a test).
- [ ] `remove` drops a property (a test).
- [ ] Reset, snapshot and restore treat dead properties as ADR-0213 decides (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; dead properties live in WebDavState (64 per resource, 8192 bytes a value, 10,000 in all, 507 past a limit); BL-2786 registers them as the webdav store, which empties on reset and is in snapshots.
- 2026-12-11: Backlog -> Doing.
