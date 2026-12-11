---
id: BL-2795
title: Add MasqueTunnelEvent and its reach to Surl.Api, Surl.Mcp and the control endpoint
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2684]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/MasqueTunnelEvent.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/MasqueTunnelEventTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2795 — Add MasqueTunnelEvent and its reach to Surl.Api, Surl.Mcp and the control endpoint

## Goal

A `MasqueTunnelEvent` record is on the instance's event stream and reaches `Surl.Api`, `Surl.Mcp` and the control endpoint as ADR-0171 requires.

## Context

Source: `Z:\repos\Surl\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) is the design. Decision 6 gives the shape: `MasqueTunnelEvent(long? ExchangeId, string Kind, string Target, string State, long DatagramsFromClient, long DatagramsToClient, long BytesFromClient, long BytesToClient)`, with `Kind` `connect-udp` or `connect-ip`, `Target` the host and port (`connect-udp`) or the target and protocol of the template (`connect-ip`), and `State` one of `opened`, `refused` and `closed`. The MASQUE server (BL-2688 and BL-2689) publishes it; this task only adds the record and its reach. Model: BL-2789's `TunnelSessionEvent` and ADR-0189's `CookieReceivedEvent`.

## Acceptance criteria

- [x] The record is in `Surl.Protocol.Abstractions` with XML doc comments, and its members are written by `WriteMembers` as ADR-0171 says (a test).
- [x] The event reaches `Surl.Api`'s event model, `surl-mcp`'s `get_exchanges` and the control endpoint, each with a test, as ADR-0171 requires.
- [x] No member holds a payload byte, a login or a `Proxy-Authorization` value (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. MasqueTunnelEvent added and carried to Surl.Api, Surl.Mcp and the control endpoint; build clean, fast tests green, four touched libraries at 0 failing members
