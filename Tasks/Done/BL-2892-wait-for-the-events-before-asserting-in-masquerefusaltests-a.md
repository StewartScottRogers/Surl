---
id: BL-2892
title: Wait for the events before asserting in MasqueRefusalTests, as BL-2873 did for MasqueFaultTests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.Masque.UnitTests/MasqueRefusalTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2892 — Wait for the events before asserting in MasqueRefusalTests, as BL-2873 did for MasqueFaultTests

## Goal

`MasqueRefusalTests` never reads the event stream before the events it asserts on were published, so it passes under load on every platform.

## Context

CI run 48984420619 (commit 4b359b7de, ubuntu-latest) failed `MasqueRefusalTests.Connect_LoginMissing_Is407WithProxyAuthenticateAndNoProxyStatusAndTheTargetIsNotNamed` with `InvalidOperationException: Sequence contains no elements`: the test took `.Single()`/`.First()` of events before the server published them. BL-2873 fixed the same race in `MasqueFaultTests.cs` (commit c0dcdd4af, "wait for the fault and tunnel events before asserting on them"); read that diff and apply its pattern to every event read in `MasqueRefusalTests.cs`. Test-only change; no `Task.Delay`.

## Acceptance criteria

- [x] Every assertion on events in `MasqueRefusalTests.cs` first waits (bounded by a `CancellationToken`) for the event it reads, as `MasqueFaultTests.cs` does since BL-2873.
- [x] The named test passes 200 runs in a row locally and the whole `Surl.Extended.Protocol.Masque.UnitTests` project passes 20 runs in a row.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

Cause: the refusal paths (`MasqueConnectUdpHandler.RefuseAsync`, `MasqueConnectIpHandler.RefuseAsync`, `MasqueConnectFaults.AnswerAsync`) wrote the answer and only then published the `refused` `MasqueTunnelEvent`, so a client (and a test) that saw the finished reply could read the event stream before the event existed. Not OS-specific; Linux scheduling lands in the window. Fix: publish before writing the answer; the tests also wait for the events they read (MasqueRefusalTests, MasqueConnectIpTests, MasqueFaultTests). No deterministic failing test is possible against the in-memory client. Runs: named test 200 of 200, whole project 20 of 20; library measures 0 failing members.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Refusal events now published before the answer is written; tests wait for the events they read; 200/200 and 20/20 runs
