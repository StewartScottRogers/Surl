---
id: BL-2789
title: Add TunnelSessionEvent and its reach to Surl.Api, Surl.Mcp and the control endpoint
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2703]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/TunnelSessionEvent.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/TunnelSessionEventTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2789 — Add TunnelSessionEvent and its reach to Surl.Api, Surl.Mcp and the control endpoint

## Goal

A `TunnelSessionEvent` record is on the instance's event stream, and reaches `Surl.Api`, `Surl.Mcp` and the control endpoint as ADR-0171 requires.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 10. ADR-0219 (BL-2703) is the design. Decision 6 gives the shape: `TunnelSessionEvent(long? ExchangeId, string Scheme, string PeerPublicKey, string State, long PacketsReceived, long PacketsSent, long BytesReceived, long BytesSent)`, with `State` one of `established`, `rekeyed` and `ended`. The WireGuard server (BL-2706 and BL-2707) publishes it; this task only adds the record and its reach. Follow ADR-0189's `CookieReceivedEvent` and ADR-0171. Name every file the reach edits in `touches` before starting (the Api, Mcp and control endpoint event tables and their tests). The event holds no key, nonce or packet bytes.

## Acceptance criteria

- [x] The record is in `Surl.Protocol.Abstractions` with XML doc comments, and its members are written by `WriteMembers` as ADR-0171 says (a test).
- [x] The event reaches `Surl.Api`'s event model, `surl-mcp`'s `get_exchanges` and the control endpoint, each with a test, as ADR-0171 requires.
- [x] No member holds key material or packet bytes (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. TunnelSessionEvent added and carried to Surl.Api, surl-mcp and the control endpoint; build clean, 34291 fast tests pass, touched libraries at 0 failing members
