---
id: BL-2693
title: Listen on a Windows named pipe in Surl.Networking
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2692]
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2693 — Listen on a Windows named pipe in Surl.Networking

## Goal

`Surl.Networking` has an `IConnectionListener` that accepts connections on a named pipe and hands each one to the protocol server as an `IConnection`, within the connection limits. The pipe's security descriptor is the one ADR-0217 sets.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. ADR-0217 (BL-2692) is the design. `UnixSocketConnectionListener` and `SocketListenerFactory` are the models. Only `Surl.Networking` constructs transports. `NamedPipeServerStream` with `PipeOptions.Asynchronous` is BCL.

Oracle: specification (ADR-0210, ADR-0217): Microsoft's named pipe documentation.

Tests: the real-pipe tests are marked `[OSCondition(OperatingSystems.Windows)]`. The behaviour ADR-0217 decides for Linux and macOS is tested on those platforms under the opposite condition, or refused with its text everywhere but Windows.

## Acceptance criteria

- [x] A test marked `[OSCondition(OperatingSystems.Windows)]` binds a pipe with a random name, connects a `NamedPipeClientStream`, exchanges bytes through the `IConnection`, and closes it.
- [x] A second bind of a name in use is a `ListenerBindException` with the `ListenerBindFailure` ADR-0217 names (a Windows test).
- [x] The pipe's access rule admits only the current user (a Windows test reading the pipe's security).
- [x] The behaviour off Windows is as ADR-0217 decides, tested under `[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass on every platform, and `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage (Windows-only branches measured on Windows).

## Notes

- `NamedPipeConnectionListener`, `NamedPipeBindRules` and `NamedPipeTransportControl` in `Surl.Networking`; `SocketListenerFactory` routes a listen URL with `NamedPipe` to it. Measured 2026-12-11: `Surl.Networking.UnitLibrary` 100% line, 100% branch, worst CRAP 7, 0 failing members.
- Access: `PipeOptions.CurrentUserOnly | FirstPipeInstance (first) | Asynchronous`, `MaxAllowedServerInstances`, 64 KiB buffers (an unbuffered pipe makes a write wait for the other end's read). A Windows test reads the DACL from a connected client and asserts every rule names the current user's SID.
- Unverified (not read from Microsoft's documentation here): that .NET sets `PIPE_REJECT_REMOTE_CLIENTS` on every Windows pipe (ADR-0217 decision 6 assumes it; no test can connect remotely); that a taken name always surfaces as `UnauthorizedAccessException`/`IOException` (both map to `AddressInUse`; the foreign-pipe and second-bind tests pass on Windows).
- A pipe has no half-close: `ShutdownSend` does nothing, so a client that reads to end-of-stream sees it only when the connection is disposed, up to the 2 s lingering read after the server finishes.
- The next instance is created before an accepted one is handed out; a refusal by the system is retried by the next `AcceptAsync` every 50 ms (the fast-test seam proves it).

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Surl.Networking listens on a Windows named pipe (NamedPipeConnectionListener), current-user-only, first-instance refusal, refused off Windows; 100% line and branch
