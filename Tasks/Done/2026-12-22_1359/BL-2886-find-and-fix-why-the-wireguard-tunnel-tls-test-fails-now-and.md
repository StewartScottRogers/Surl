---
id: BL-2886
title: Find and fix why the WireGuard tunnel TLS test fails now and then
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Proxy/Surl.Extended.Protocol.WireGuard.UnitTests, Foundation/Surl.TunnelIp.UnitLibrary]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2886 — Find and fix why the WireGuard tunnel TLS test fails now and then

## Goal

`WireGuardTunnelTlsTests.Https_ServedInsideTheTunnel_IsFetchedOverTlsAndTheConnectionHasItsSession` passes every run.

## Context

BL-2792 (504967a9a) added TLS inside the WireGuard tunnel: `TcpConnection.UpgradeToTlsAsync` in `Surl.TunnelIp` over `ITlsStreamUpgrader`, close_notify before FIN, and a zero-length read that waits for data because `SslStream` starts with one. On 2026-12-12 the BL-2865 lane saw this test fail once in a whole fast-suite run and pass on two reruns; its change touched nothing in it. BL-2873 found the same kind of fault in a test client (a frame read before all of it had arrived) and BL-2842 another (every packet assumed to have a body) — check the test's own TCP client and the wait conditions first.

## Acceptance criteria

- [x] The cause is named in Notes with file and line, from reading the code and a run that reproduces it (or a deterministic test that shows it).
- [x] The fix is made, and a test that failed before it passes now.
- [x] The test passes 200 runs in a row (`dotnet test --filter` in a loop), and the whole WireGuard test project passes 20 runs in a row.
- [x] No test is deleted or weakened; any library changed keeps 100% line and branch coverage, measured with `Measure-CodeQuality.ps1`.

## Notes

Cause: a test-double race, not the TLS upgrade. `ScriptedDatagramFlow.Sent` (TestDoubles.cs, was line 85) was a plain `List<byte[]>` that the tunnel's threads appended to (`SendAsync`) while the test's `TunnelClient.TakePackets` (TunnelTestKit.cs, was lines 173-180) enumerated it and then read `Flow.Sent.Count`. A list read as it grows can throw, hand back a torn entry (null), or let a datagram arrive between the enumeration and the `Count` read, which is then skipped for good: the client never sees that TCP segment and the 60 s timeout or a thrown exception fails the test. It shows only when the server's TLS tasks send while the client polls, i.e. under suite load. TcpConnection's TLS upgrade (zero-length read, close_notify before FIN) was read and is not at fault.

Fix: `Sent` now returns a copy taken under the lock `SendAsync` adds under, and `TakePackets` and `TakeIpv6Packets` read that snapshot once for both the enumeration and the new `consumed`. Test: `ScriptedDatagramFlowTests.Sent_ReadWhileAnotherThreadSends_TakesEveryDatagramOnceAndInOrder` failed before (ArgumentOutOfRangeException from a torn read) and passes now.

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The WireGuard TLS test's flow double is read under a lock; 200 single and 20 project runs pass
