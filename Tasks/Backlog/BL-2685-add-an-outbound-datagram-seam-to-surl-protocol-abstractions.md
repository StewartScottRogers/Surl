---
id: BL-2685
title: Add an outbound datagram seam to Surl.Protocol.Abstractions
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2684]
touches: [Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2685 — Add an outbound datagram seam to Surl.Protocol.Abstractions

## Goal

`Surl.Protocol.Abstractions` has an interface through which a protocol server opens an outbound UDP flow to a host and port, and sends and receives datagrams on it. An in-memory implementation lets tests stand in for the far side.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) names the seam. Protocol servers never construct `UdpClient` (root `CLAUDE.md`), so MASQUE's CONNECT-UDP needs this.

The models are `IOriginConnector`, `OriginConnectionRequest`, `OriginConnectionException` and `InMemoryOriginConnector` for TCP, and `IDatagramFlow` and `InMemoryDatagramFlow` for inbound datagrams.

This is a shared contract. That is why `touches` names the whole project: it runs apart from protocol tasks, and lands before the MASQUE server (SKILL.md).

## Acceptance criteria

- [ ] The interface, its request type and its failure type exist with XML doc comments, named as ADR-0216 names them.
- [ ] The in-memory implementation records datagrams sent, delivers datagrams a test queues, and can be told to refuse a destination (tests).
- [ ] Cancellation and disposal end a pending receive (tests).
- [ ] `ProtocolIsolationTests` still passes.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Abstractions.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
