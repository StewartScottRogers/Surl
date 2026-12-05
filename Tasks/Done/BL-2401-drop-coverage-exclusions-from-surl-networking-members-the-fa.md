---
id: BL-2401
title: Drop coverage exclusions from Surl.Networking members the fast tests already reach
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2401 — Drop coverage exclusions from Surl.Networking members the fast tests already reach

## Goal

Every `[ExcludeFromCodeCoverage]` left in `Surl.Networking.UnitLibrary` excludes only code no fast test can reach,
and its justification says so truthfully; the library stays at 100% line and branch coverage.

## Context

Coverage audit of `factory/phase-1` at 224e673a3 (2026-12-05). `Surl.Networking.UnitLibrary` reports 100 / 100 with
35 members excluded, most justified as "binds sockets; covered by the integration tests". That premise no longer
holds: fast tests (no `TestCategory("Integration")`) bind and accept on loopback and on socket files.

- `SocketListenerFactory.StartConnectionListenerAsync`, `Foundation/Surl.Networking.UnitLibrary/SocketListenerFactory.cs:52`,
  is excluded with "Delegates to the listeners' StartAsync, which bind sockets; covered by SocketListenerFactoryTests
  and UnixSocketConnectionListenerTests". It holds a branch (`listenUrl.UnixSocket is null`), and
  `SocketListenerFactoryTimeProviderTests` (a fast test class) reaches both arms:
  `StartConnectionListenerAsync_TcpListenUrl_AcceptedConnectionsPeekOnTheFactorysClock` on `127.0.0.1:0` and
  `StartConnectionListenerAsync_UnixListenUrl_AcceptedConnectionsPeekOnTheFactorysClock` on a socket file. This
  exclusion hides logic a fast test reaches.
- The same fast tests bind, accept on and dispose a `TcpConnectionListener`, so the exclusions at
  `TcpConnectionListener.cs` lines 28, 43, 51, 68, 87, 104, 114, 125, 150, 154, 158, 162, 166, 181 and 200 ("covered
  by the integration tests") need checking one by one: what a loopback fast test reaches is not excludable.
- `UnixSocketConnectionListenerTests` (22 fast tests) already bind socket files, which is why
  `UnixSocketConnectionListener` carries only three narrow exclusions (lines 164, 214, 258) with platform reasons.
  Those three are justified and stay.

## Acceptance criteria

- [x] `[ExcludeFromCodeCoverage]` is removed from `SocketListenerFactory.StartConnectionListenerAsync`, and the
      report shows it at 100% line and branch from the fast tests.
- [x] Each `TcpConnectionListener` exclusion listed above is either removed (its member reached by a fast test) or
      kept with a justification naming the specific outcome no fast test can produce on demand; the Notes list
      which.
- [x] The `UdpDatagramListener`, `UdpDatagramSocket`, `SocketDataConnectionSockets`, `SocketTransportControl` and
      `SharedPortListenerPair` exclusions are checked the same way and the Notes list the outcome.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary` (after a full run) shows 100 / 100, no method
      past complexity 10, and fewer exclusions than the 35 listed on 2026-12-05.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green on Windows, with no new
      Windows-only path or behaviour in the tests.

## Notes

- Filed by the coverage audit for `test-writer`. Only attributes and their justifications change in production
- Outcome. Dropped: every exclusion on `SocketListenerFactory`, `TcpConnectionListener`, `SharedPortListenerPair`, `UdpDatagramListener`, `UdpDatagramSocket`, `SocketDataConnectionSockets` and `SocketTransportControl` (29 of 35), by turning their loopback tests into fast tests (classes lost `Integration`; host-name and DNS-failure tests keep it) and adding five loopback tests. Kept, each narrowed to an extracted member whose `SocketException` arm needs a client that reset at a chosen instant and a platform-dependent system answer: `TcpConnectionListener.DescribeAccepted`, `SocketDataConnectionSockets.TransportOfAccepted`, `SocketTransportControl.RefuseToLinger`. The three Unix ones stay. `DisposeAsync` is no longer async, so it has no unreachable async branch. Measured: 100 line, 100 branch, 6 exclusions in the library.
  code; no behaviour changes.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Networking socket members covered by fast loopback tests; exclusions 35 to 6, 100/100
