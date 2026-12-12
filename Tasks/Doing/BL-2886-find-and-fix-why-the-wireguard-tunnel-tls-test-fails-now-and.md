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
completed:
---
# BL-2886 — Find and fix why the WireGuard tunnel TLS test fails now and then

## Goal

`WireGuardTunnelTlsTests.Https_ServedInsideTheTunnel_IsFetchedOverTlsAndTheConnectionHasItsSession` passes every run.

## Context

BL-2792 (504967a9a) added TLS inside the WireGuard tunnel: `TcpConnection.UpgradeToTlsAsync` in `Surl.TunnelIp` over `ITlsStreamUpgrader`, close_notify before FIN, and a zero-length read that waits for data because `SslStream` starts with one. On 2026-12-12 the BL-2865 lane saw this test fail once in a whole fast-suite run and pass on two reruns; its change touched nothing in it. BL-2873 found the same kind of fault in a test client (a frame read before all of it had arrived) and BL-2842 another (every packet assumed to have a body) — check the test's own TCP client and the wait conditions first.

## Acceptance criteria

- [ ] The cause is named in Notes with file and line, from reading the code and a run that reproduces it (or a deterministic test that shows it).
- [ ] The fix is made, and a test that failed before it passes now.
- [ ] The test passes 200 runs in a row (`dotnet test --filter` in a loop), and the whole WireGuard test project passes 20 runs in a row.
- [ ] No test is deleted or weakened; any library changed keeps 100% line and branch coverage, measured with `Measure-CodeQuality.ps1`.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
