---
id: BL-2541
title: Serve XMPP rosters and offline messages from a seedable store
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2541 — Serve XMPP rosters and offline messages from a seedable store

## Goal

A test can seed an XMPP roster and offline messages, read back what was sent, and reset it between tests, like every
other messaging protocol.

## Context

From the 2026-12-10 stand-in fitness audit: `ExtendedProtocolServers.cs:193-200` builds XMPP from options only, with no
store or bus; `XmppStanzaRouter.cs:165-171, 258-259` return an empty roster ("there are no rosters") and drop directed
presence. XMPP is an extended server (ADR-0083): judge it by RFC 6120/6121.

## Acceptance criteria

- [x] An ADR decides whether rosters and offline messages live in a new `xmpp` store or reuse the message bus.
- [x] Operations to add a roster item and an offline message, seedable through `--seed`, `Surl.Api`, control and MCP;
      the roster is served on request and offline messages delivered at login (RFC 6121), with byte-script tests.
- [x] Reset, snapshot and restore work and publish store changes, with tests.
- [x] `--aihelp` text for XMPP matches.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G5).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivered by a subagent lane, started 19:36 UTC. Design in ADR-0204: the `xmpp` store over `XmppAccountBook` (roster items, offline messages; add_roster_item, add_offline_message, list_roster_items, list_offline_messages); a roster get serves the seeded items; held messages are delivered with an XEP-0203 delay on available presence of priority 0 or more; live chat or normal messages to an account in the book with no available stream are held. Coverage: Xmpp, Composition and Cli libraries 100/100, 0 failing members. Follow-up filed: BL-2567 (roster set, presence routing).
- 2026-12-10: Doing -> Done. XMPP rosters and offline messages are seedable, served and resettable through the xmpp store (ADR-0204)
