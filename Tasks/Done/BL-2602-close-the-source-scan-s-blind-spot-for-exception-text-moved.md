---
id: BL-2602
title: Close the source scan's blind spot for exception text moved into properties and helpers (ADR-0207)
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2597]
touches: [Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScan.cs, Foundation/Surl.Protocol.Abstractions.UnitTests/PeerDisclosureSourceScanTests.cs, Documentation/Planning/Decisions/ADR-0207-the-cross-server-check-of-what-a-peer-may-learn.md]
requirement: NFR-019
created: 2026-12-11
completed: 2026-12-11
---
# BL-2602 — Close the source scan's blind spot for exception text moved into properties and helpers (ADR-0207)

## Goal

`PeerDisclosureSourceScan` no longer passes exception text that is moved out of a catch through a property, a returned `Exception` or a helper, or ADR-0207 states plainly how each such site is reviewed instead. Every site BL-2595 to BL-2599 restructured that way is listed and proved operator-only by a test.

## Context

ADR-0207 layer 1 (BL-2577) flags exception text read inside a `catch` block. Its `KnownHits` fixes (BL-2595, BL-2596, BL-2598, BL-2599, and BL-2597 still running) found one real leak, the AMQP 0-9-1 close text. Most other sites wrote the text only to the operator's log. To clear the scan, several lanes moved the text somewhere it cannot see:
- `Reason` properties: `DnsOverQuicProtocolException`, `KafkaMalformedRequestException`, `SftpSessionEndedException`.
- A returned `Exception`: `Amqp0ExchangeFiles.WriteAsync`, the message-bus storage-failure helper, `OpenUploadAsync`.
- Helpers: `StorageFailureText`, `SftpWriteFailure(message, cause)`, `RefuseAfterFailureAsync`, the FTP `NoteFailedTransfer` overload.
- `Because` factories: the load exceptions.

Each lane judged its site operator-only, but the scan proved nothing about it, and a real leak written the same way would pass too.

Decide, in an ADR-0207 amendment marked "Decided by Claude under Stewart's delegation", between:
- (a) widening the scan to follow such values, for example flag any member that returns or stores text derived from a caught exception and is written to a peer-bound writer;
- (b) one shared, named shape for "exception text for the operator's log only", such as a type the scan recognises and which cannot be written to a peer, and moving every site onto it;
- (c) another approach, with its reasons.

The existing layer-2 tests (`PlantedPeerSecrets`) already prove the peer's bytes for each scheme, so weigh how much layer 1 must add.

## Acceptance criteria

- [x] ADR-0207 has an amendment choosing the approach, with the reasons and the rejected options.
- [x] Every site listed above is either caught by the widened scan and shown operator-only, or moved onto the chosen shape. A test pins that a planted exception message at a representative site never reaches the peer's bytes.
- [x] A new test plants a peer-bound write of exception text routed through a property or helper, and shows the check fails on it.
- [x] `PeerDisclosureSourceScanTests` passes, the whole fast suite is green, and every production library changed is at 100% line and branch coverage measured with `Measure-CodeQuality.ps1 -Library`.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Scan follows exception text to where it is extracted; 45 sites listed with proof projects (ADR-0207 Amendment 4)
