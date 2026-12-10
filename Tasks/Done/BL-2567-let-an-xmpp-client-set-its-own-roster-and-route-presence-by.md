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
completed: 2026-12-10
---
# BL-2567 — Let an XMPP client set its own roster and route presence by the seeded roster

## Goal

A test client can add, update and remove its own roster items with a roster set (RFC 6121 2.3), the account's other streams get roster pushes, and directed and subscription presence is routed by the roster of the xmpp store.

## Context

Follow-up of BL-2541 (ADR-0204), which seeds and serves rosters and offline messages but leaves a roster set answered service-unavailable and drops directed and subscription presence (XmppStanzaRouter). Judged by RFC 6121 sections 2 and 3 (ADR-0083).

## Acceptance criteria

- [x] A roster set adds, replaces or removes an item in the xmpp store, is answered with an empty result and pushed to the account's other interested streams, with byte-script tests.
- [x] Directed presence and presence subscription requests follow the roster, with byte-script tests.
- [x] Reset, snapshot, restore and --aihelp match; Measure-CodeQuality.ps1 -Library reports 0 failing members for each library changed.

## Notes

Extended XmppAccountBook (ChangeRosterItem, PendingOut/PendingIn on XmppRosterItem), new XmppRosterRouting and XmppRosterText; ADR-0204 amended. Not served: ver, probes, presence on approval/cancel (ADR-0204 amendment item 6).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivered by a subagent; started 20:1x UTC, integrating from 20:21:32Z. Measure-CodeQuality -Library Surl.Extended.Protocol.Xmpp.UnitLibrary: line 100, branch 100, 0 failing.
- 2026-12-10: Doing -> Done. A client sets its own XMPP roster with pushes, and directed and subscription presence is routed by the roster
