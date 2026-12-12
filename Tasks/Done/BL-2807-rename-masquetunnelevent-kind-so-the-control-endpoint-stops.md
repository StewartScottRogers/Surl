---
id: BL-2807
title: Rename MasqueTunnelEvent.Kind so the control endpoint stops calling it fault_kind
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2795]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary/MasqueTunnelEvent.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/MasqueTunnelEventTests.cs, Application/Surl.Control.UnitLibrary, Application/Surl.Control.UnitTests, Application/Surl.Mcp.UnitLibrary, Application/Surl.Mcp.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2807 — Rename MasqueTunnelEvent.Kind so the control endpoint stops calling it fault_kind

## Goal

The MASQUE tunnel kind (`connect-udp` or `connect-ip`) reaches the control endpoint and surl-mcp under one truthful name, `tunnel_kind`. Today the control endpoint calls it `fault_kind` and surl-mcp calls it `masque_kind`.

## Context

BL-2795 (8e118671b) added `MasqueTunnelEvent` with a member named `Kind`. The control endpoint's JSON writer and its guard test map any member called `Kind` to `fault_kind`, because `kind` already names the event and `FaultInjectedEvent.Kind` came first. The result is that a MASQUE tunnel's kind is published as `fault_kind`. That breaks CLAUDE.md's "say what it does" rule: a test reading the stream would believe a fault happened. surl-mcp publishes it as `masque_kind`, so the two hosts disagree.

Rename the record's member to `TunnelKind`. No release carries the event yet, so the rename is free. It then reaches both hosts as `tunnel_kind`. Leave `FaultInjectedEvent`'s `fault_kind` as it is.

## Acceptance criteria

- [x] `MasqueTunnelEvent` has `TunnelKind` and no member named `Kind`. Its XML doc no longer explains a `fault_kind` mapping.
- [x] The control endpoint's JSON for a `masque_tunnel` event carries `tunnel_kind` and no `fault_kind`. A control test pins this.
- [x] surl-mcp's event output for the same event carries `tunnel_kind`. A test pins it, and the Mcp `CLAUDE.md` and README match.
- [x] Every library touched stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. TunnelKind rename done; control and surl-mcp write tunnel_kind; tests pin both
