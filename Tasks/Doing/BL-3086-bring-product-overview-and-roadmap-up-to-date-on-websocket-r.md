---
id: BL-3086
title: Bring Product-Overview and Roadmap up to date on WebSocket, releases and pass rates
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Product/Product-Overview.md, Documentation/Planning/Roadmap.md, Protocols/Messaging/Surl.MessageBus.UnitLibrary/BusConnection.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3086 — Bring Product-Overview and Roadmap up to date on WebSocket, releases and pass rates

## Goal

`Product-Overview.md` and `Roadmap.md` are true about WebSocket, releases and pass rates.

## Context

Found by an audit on 2026-12-30; verify each against the code. `Product-Overview.md` about lines 559-560 says there is no
WebSocket over HTTP/2 (ADR-0227, `--ws-extended-connect`, adds it), and about line 330 says no subprotocol is ever
selected (ADR-0225, `--ws-subprotocol`). `Roadmap.md` about lines 150-151 names `v0.1.18` as the latest release (it is
`v1.0.0`), and about lines 165-166 says three platforms have no pass-rate row (the pass-rate file has them).

## Acceptance criteria

- [ ] Each of the four statements matches the code, the tags and the pass-rate file.
- [ ] The `includeRetained` comment in `Protocols/Messaging/Surl.MessageBus.UnitLibrary/BusConnection.cs` names every protocol that asks for retained messages (found by BL-3080).
- [ ] The fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
