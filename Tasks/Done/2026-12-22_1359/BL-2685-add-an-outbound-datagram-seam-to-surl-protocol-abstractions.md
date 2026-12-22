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
completed: 2026-12-11
---
# BL-2685 — Add an outbound datagram seam to Surl.Protocol.Abstractions

## Goal

`Surl.Protocol.Abstractions` has an interface through which a protocol server opens an outbound UDP flow to a host and port, and sends and receives datagrams on it. An in-memory implementation lets tests stand in for the far side.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 6. ADR-0216 (BL-2684) names the seam. Protocol servers never construct `UdpClient` (root `CLAUDE.md`), so MASQUE's CONNECT-UDP needs this.

The models are `IOriginConnector`, `OriginConnectionRequest`, `OriginConnectionException` and `InMemoryOriginConnector` for TCP, and `IDatagramFlow` and `InMemoryDatagramFlow` for inbound datagrams.

This is a shared contract. That is why `touches` names the whole project: it runs apart from protocol tasks, and lands before the MASQUE server (SKILL.md).

## Acceptance criteria

- [x] `IUdpOriginConnector` (`ConnectAsync(host, port, timeout, token)`) and `IUdpOriginFlow` (`SendAsync`, `ReceiveAsync` returning the datagram length, `-1` once disposed) exist with XML doc comments, as ADR-0216 decision 4 gives them. Failures are the existing `OriginConnectionException` and `OriginConnectionFailure` (no new failure type).
- [x] The in-memory implementation records datagrams sent, delivers datagrams a test queues, and can be told to refuse a destination (tests).
- [x] Cancellation and disposal end a pending receive (tests).
- [x] `ProtocolIsolationTests` still passes.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Abstractions.UnitLibrary` stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0216 (BL-2684) decided: the seam is a connected-flow `IUdpOriginConnector` and `IUdpOriginFlow` with `InMemoryUdpOriginConnector`; the failure type is the existing `OriginConnectionException`; criterion 1 names them.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Resumed after a coordinator crash; Measure-CodeQuality.ps1 -Library Surl.Protocol.Abstractions.UnitLibrary reports 0 failing members; criteria ticked.
- 2026-12-11: Doing -> Done. Outbound UDP seam (IUdpOriginConnector, IUdpOriginFlow, in-memory double) added; build and fast tests green; coverage measured 0 failing members.
