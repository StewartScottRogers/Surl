---
id: BL-3223
title: Add the three missing final newlines that fail dotnet format
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests/WebTransportApplicationProtocolEchTests.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests/MasqueApplicationProtocolEchTests.cs, Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests/UnitTestSlowUnwindingWatchConnection.cs]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3223 — Add the three missing final newlines that fail dotnet format

## Goal

`dotnet format Surl.slnx --verify-no-changes` exits 0.

## Context

Found by BL-3217 (2026-12-31): the three files in `touches` lack a final newline.

## Acceptance criteria

- [x] `dotnet format Surl.slnx --verify-no-changes` exits 0.

## Notes

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. dotnet format Surl.slnx --verify-no-changes exits 0
