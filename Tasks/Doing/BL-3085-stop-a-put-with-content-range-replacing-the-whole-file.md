---
id: BL-3085
title: Stop a PUT with Content-Range replacing the whole file
priority: High
assignee: Claude
pipeline: protocol
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-30
completed:
---
# BL-3085 — Stop a PUT with Content-Range replacing the whole file

## Goal

A `PUT` with `Content-Range` never replaces a stored file with only the part sent.

## Context

`curl -C 10 -T f.txt http://…/p.txt` against `surl --allow-uploads` sends `Content-Range: bytes 10-22/23` and 13
bytes. `surl` answers `204` and the file becomes those 13 bytes; curl exits 0 (pinned 8.21.0, measured 2026-12-30).
The HTTP library never reads `Content-Range` from a request. RFC 9110 section 14.5: patch at the offset, or answer
`400` and leave the file. Prefer patching, since a complete mate supports resumed upload; ADR-0133 does not cover it.
HTTP/2 and HTTP/3 share the answerer.

## Acceptance criteria

- [ ] A test replays the measured request and the stored file holds the old first 10 bytes followed by the 13 sent.
- [ ] A range that cannot be applied is refused and the file is unchanged, shown by a test.
- [ ] An ADR or an amendment to ADR-0133 records the behaviour.
- [ ] Pinned upstream curl `-C <offset> -T` against `surl` leaves the expected file.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` reports no failing member.
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
