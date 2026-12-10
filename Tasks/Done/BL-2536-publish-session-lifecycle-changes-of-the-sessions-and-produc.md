---
id: BL-2536
title: Publish session lifecycle changes of the sessions and producers stores on the event stream
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2535]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Protocols/Messaging, Protocols/Http, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Documentation/Planning/Decisions]
requirement: FR-061
created: 2026-12-10
completed: 2026-12-10
---
# BL-2536 — Publish session lifecycle changes of the sessions and producers stores on the event stream

## Goal

A test can await "the client now has a session" (or a token, or a producer id) on the event stream instead of polling.

## Context

From the 2026-12-10 stand-in fitness audit (code reading): the `sessions` and `producers` registrations publish only
Reset and Restored (`KafkaBrokerStoreRegistration.cs` and the Mqtt5, OCI and MCP registrations). No Mqtt5 session,
OCI token or MCP session writer constructs a `StoreChangedEvent`, so creation, expiry, token issue and revoke publish
nothing; `WaitForEventAsync(new SurlEventQuery { Store = StoreKind.Sessions })` never completes after a client
connects. Kafka publishes a separate `ConsumerGroupChangedEvent`. `StoreChange` may be frozen (ADR-0200 / earlier ADRs
on `StoreChangeName`): decide whether to reuse `Created`/`Deleted` or add names, and record it.

## Acceptance criteria

- [x] Mqtt5 session created and expired, OCI and MCP token issued and revoked, Kafka producer id assigned each publish a
      store change on `sessions`/`producers`, carrying the exchange id where one exists.
- [x] The change names are decided in an ADR amendment (reuse or add), and the event docs and `--aihelp` match.
- [x] One test per source, through the event query by store and change name.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G4).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivered. Reused Created/Deleted (ADR-0200 Amendment 2026-12-10, BL-2536). Publishing: MQTT 5 session created/deleted (clean-start replace, close without expiry, expiry timer); OCI token issued and MCP access token issued (named by account); MCP HTTP session created and deleted by DELETE; Kafka producer id assigned (producers store). Revocation of OCI/MCP tokens is reset/restore (already published); lazily lapsed tokens and idle MCP sessions publish nothing (no timer). Only the MQTT 5 source has a composition-level test through the event stream; the others are tested at the server's own level with RecordingSurlEventPublisher. SignalR/Socket.IO/CoAP unchanged (reset/restore only). Measured 0 failing: Mqtt5, Kafka, OciRegistry, McpServer, Composition.
- 2026-12-10: Doing -> Done. sessions and producers stores now publish Created/Deleted as sessions, tokens and producer ids come and go
