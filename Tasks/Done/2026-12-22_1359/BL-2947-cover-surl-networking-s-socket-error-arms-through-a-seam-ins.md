---
id: BL-2947
title: Cover Surl.Networking's socket error arms through a seam instead of excluding them
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-17
completed: 2026-12-17
---
# BL-2947 — Cover Surl.Networking's socket error arms through a seam instead of excluding them

## Goal

Every `[ExcludeFromCodeCoverage]` in `Surl.Networking.UnitLibrary` that a fast, platform-neutral test can reach through a seam is gone and covered. The ones that stay are each justified by a reason checked in this task.

## Context

The 2026-12-17 coverage audit found `Surl.Networking` at 100% line and branch coverage, but only with nine exclusions. Most of them say "no fast test can make it happen on demand" about a `SocketException` arm. An exclusion hides untested error handling, and a stand-in's error paths are exactly what a test suite leans on (root CLAUDE.md, "Fault-injectable").

The nine:
- `SocketDataConnectionSockets.cs:68`: a SocketException arm, client reset between accept and the calls.
- `SocketTransportControl.cs:37`: a SocketException arm, peer reset and then the linger option refused (macOS).
- `TcpConnectionListener.cs:181`: a SocketException arm, client reset between accept and the reads.
- `UnixSocketConnectionListener.cs:214`: a SocketException arm, peer vanished between accept and read.
- `VmSocketConnectionListener.cs:209`: a SocketException arm, the same.
- `UnixSocketConnectionListener.cs:258`: an ArgumentException arm, thrown only by the macOS runtime.
- `UnixSocketConnectionListener.cs:164`: File.SetUnixFileMode runs off Windows only.
- `NativeSocketCall.cs:11` and `VsockSocketFactory.cs:43`: Linux C library calls.

The approach: give the throwing operation a narrow internal seam, such as a delegate or a small interface that the production code passes the real Socket call through. A test can then hand in one that throws, and drive each arm in a unit test on every OS. This library is the only one allowed to construct sockets (root CLAUDE.md), so the seam stays inside it. Keep it AOT-safe: no reflection, no mocking library (BCL and MSTest only). Do not add a seam where it would cost more clarity than it buys. The native-call wrappers (NativeSocketCall, VsockSocketFactory) are expected to stay excluded; confirm or refute that. Each method stays at or below complexity 10, and the CRAP score stays at or below 30.

## Acceptance criteria

- [x] Each of the nine exclusions is either removed with a test that drives its arm (test name in the Log), or kept with a justification this task checked (reason in the Log).
- [x] Measure-CodeQuality.ps1 on Surl.Networking.UnitLibrary shows 100% line, 100% branch, worst complexity at most 10, and worst CRAP at most 30 (figures in the Log).
- [x] New tests pass on every OS: no OS-only API, path or error text outside a test marked with [OSCondition].
- [x] Clean whole-solution build with -warnaserror, and the fast suite is green.

## Notes

## Log

- 2026-12-17: Created.
- 2026-12-17: Backlog -> Doing.
- 2026-12-17: Removed 8 of the 9 exclusions; kept NativeSocketCall.cs:11. Seams: new internal `AcceptedSocketReading` (ReadOrReleaseLost, RemoteEndPointOrNull, IgnoreGoneConnection take the socket call as a delegate), `UnixSocketConnectionListener.MakeOwnerOnly(address, isWindows, setMode)` and `AcceptOrDropClient(accept, token)`.
  - SocketDataConnectionSockets.TransportOfAccepted, TcpConnectionListener.DescribeAccepted: `AcceptedSocketReadingTests.ReadOrReleaseLost_WhenTheClientHasReset_ReleasesTheSocketAndThrowsAcceptedSocketLost` (callers share the helper; their happy path is covered by the loopback tests).
  - SocketTransportControl.RefuseToLinger: `IgnoreGoneConnection_WhenTheCallIsRefused_ReturnsNormally`.
  - UnixSocketConnectionListener and VmSocketConnectionListener RemoteEndPointOf: `RemoteEndPointOrNull_WhenThePeerVanished_ReturnsNull`.
  - UnixSocketConnectionListener.AcceptOrDropClient (ArgumentException): `AcceptOrDropClient_WhenTheRuntimeCannotCopyThePeerAddress_DropsTheClient`.
  - UnixSocketConnectionListener.MakeOwnerOnly: `MakeOwnerOnly_OffWindowsForAFile_SetsOwnerReadAndWrite`, `MakeOwnerOnly_OnWindowsOrForAnAbstractName_SetsNothing`.
  - VsockSocketFactory.Create(): `VsockCreate_OnAnyPlatform_MakesASocketOrIsRefusedWithASocketException` (a socket on Linux with vsock, a SocketException elsewhere; both accepted).
  - Kept: NativeSocketCall (whole class). Its success branch (descriptor >= 0) and the errno read exist only on Linux, and DllNotFound versus a real libc differ by OS, so no platform-neutral fast test covers both branches; confirmed.
  - Measure-CodeQuality.ps1 -Library Surl.Networking.UnitLibrary (2026-12-17 23:16): line 100%, branch 100%, 426 members, 0 failing, worst CRAP 7; complexity gated at 10 by the build (warnaserror clean).
- 2026-12-17: Doing -> Done. Eight of nine exclusions removed via seams and AcceptedSocketReadingTests; NativeSocketCall kept
