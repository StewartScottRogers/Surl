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
completed: 2026-12-30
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

- [x] Each of the four statements matches the code, the tags and the pass-rate file.
- [x] The `includeRetained` comment in `Protocols/Messaging/Surl.MessageBus.UnitLibrary/BusConnection.cs` names every protocol that asks for retained messages (found by BL-3080).
- [x] The fast tests pass.

## Notes

Checked against the code, the tags, nuget.org and the pass-rate file on 2026-12-30. Also corrected the same-kind claims beside the four named: `wss` offering h2 under `--ws-extended-connect h2` and the NuGet version ranges. No pass-rate `1.0.0` row for `osx-arm64`: that leg is left out of `release.yml` (Stewart, 2026-12-23).

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Product-Overview, Roadmap and the includeRetained comment are true about WebSocket, releases, pass rates and retained messages
