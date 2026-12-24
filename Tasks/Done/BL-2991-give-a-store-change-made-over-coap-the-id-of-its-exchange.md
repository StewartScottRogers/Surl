---
id: BL-2991
title: Give a store change made over CoAP the ID of its exchange
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-2991 — Give a store change made over CoAP the ID of its exchange

## Goal

A test can tie a store change to the CoAP request that made it.

## Context

Surly's report 5 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md): with `Surl.Api`, a `PUT` over `http` records a `StoreChangedEvent` with `ExchangeId` 1, and the same `PUT` over `coap` records null, while its `ExchangeStartedEvent` has 1. Not yet reproduced here. Find how the HTTP servers give the store the exchange ID and why CoAP does not, then check whether any other protocol server that writes to a store has the same gap.

## Acceptance criteria

- [x] A test that failed before the fix shows a CoAP `PUT`, `POST` and `DELETE` recording store changes with the ID of their exchange.
- [x] Every other protocol server that writes to a shared store has been checked, and each gap is fixed or filed as a task.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

Reproduced: `CoapStoreChangeExchangeIdTests` failed before the fix (`ExchangeId` null). Cause: `CoapResourceAnswerer` mapped paths with `MapRequestPathForScheme`, which names no exchange, where the HTTP servers use `MapRequestPathForCaller` with `ContentCaller.ForExchange`. The answerer now takes that caller, built per request. The store's out-of-space `FaultPoint` now carries the exchange ID and listen URL too.

Checked by reading every `StoreChangedEvent` publisher and every call that writes to the content store, mail store, message bus, keyspace and directory. FTP, SFTP/SCP, SMB, TFTP, HTTP, WebDAV content, RTSP, S3, Azure, GCS, OCI, MCP, SMTP, IMAP, POP3, Redis keys, MQTT 5 sessions and XMPP already name the exchange; LDAP changes its directory only for the test. Gaps filed: message bus changes from every broker (BL-2995 to BL-3000), object metadata (BL-3001), WebDAV state (BL-3002), telemetry exports and compression dictionary use (BL-3003). These gaps were found by reading, not by running.

Coverage (Microsoft code coverage, `Surl.Extended.Protocol.Coap.UnitTests`, 420 passed): `Surl.Extended.Protocol.Coap.UnitLibrary` 100% line, 100% branch.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. A store change made over CoAP names its exchange; the same gap elsewhere is filed as BL-2995 to BL-3003
