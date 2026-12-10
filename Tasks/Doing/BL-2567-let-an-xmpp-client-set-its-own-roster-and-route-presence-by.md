---
id: BL-2567
title: Let an XMPP client set its own roster and route presence by the seeded roster
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Xmpp.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2567 — Let an XMPP client set its own roster and route presence by the seeded roster

## Goal

A test client can add, update and remove its own roster items with a roster set (RFC 6121 2.3), the account's other streams get roster pushes, and directed and subscription presence is routed by the roster of the xmpp store.

## Context

Follow-up of BL-2541 (ADR-0204), which seeds and serves rosters and offline messages but leaves a roster set answered service-unavailable and drops directed and subscription presence (XmppStanzaRouter). Judged by RFC 6121 sections 2 and 3 (ADR-0083).

## Acceptance criteria

- [ ] A roster set adds, replaces or removes an item in the xmpp store, is answered with an empty result and pushed to the account's other interested streams, with byte-script tests.
- [ ] Directed presence and presence subscription requests follow the roster, with byte-script tests.
- [ ] Reset, snapshot, restore and --aihelp match; Measure-CodeQuality.ps1 -Library reports 0 failing members for each library changed.

## Notes

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
