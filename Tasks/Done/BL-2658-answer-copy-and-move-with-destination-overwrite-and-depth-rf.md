---
id: BL-2658
title: Answer COPY and MOVE with Destination, Overwrite and Depth (RFC 4918 sections 9.8 and 9.9)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2657]
touches: [Protocols/Http/Surl.WebDav.UnitLibrary, Protocols/Http/Surl.WebDav.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2658 — Answer COPY and MOVE with Destination, Overwrite and Depth (RFC 4918 sections 9.8 and 9.9)

## Goal

`COPY` and `MOVE` copy or move a file or a folder to the `Destination` on the same listener. They honour `Overwrite: T` and `Overwrite: F`, and `Depth` for `COPY`, and answer `201`, `204`, `207`, `412` or `502` as the RFC says.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 25. ADR-0213 (BL-2650) is the design. BL-2657 built the write path.

A `Destination` on another authority is `502 Bad Gateway` (section 9.8.5). Dead properties move with the resource once BL-2659 lands, and locks are honoured once BL-2660 lands. Whichever of those tasks runs second adds that link, so this task does not wait for them.

Oracle: specification (ADR-0210): RFC 4918 sections 9.8 and 9.9, and 10.3 (`Destination`) and 10.6 (`Overwrite`).

## Acceptance criteria

- [x] `COPY` of a file and of a folder, with `Depth: 0` and `Depth: infinity`, answers `201` to a new destination and `204` over an existing one with `Overwrite: T` (tests).
- [x] `Overwrite: F` over an existing destination is `412` (a test).
- [x] `MOVE` removes the source, and a cross-authority destination is `502` (tests).
- [x] Each change publishes the content store's events (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0213 (BL-2650) decided; Destination is mapped through MapRequestPathForCaller; another authority is 502; MOVE is RenameEntry within a share, copy then delete otherwise; dead properties move through the webdav store (BL-2786).
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. COPY and MOVE answered by CopyMoveAnswerer; Surl.WebDav.UnitLibrary measured 100% line and branch
