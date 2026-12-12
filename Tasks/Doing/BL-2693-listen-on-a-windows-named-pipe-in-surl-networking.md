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
completed:
---
# BL-2693 — Listen on a Windows named pipe in Surl.Networking

## Goal

`Surl.Networking` has an `IConnectionListener` that accepts connections on a named pipe and hands each one to the protocol server as an `IConnection`, within the connection limits. The pipe's security descriptor is the one ADR-0217 sets.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. ADR-0217 (BL-2692) is the design. `UnixSocketConnectionListener` and `SocketListenerFactory` are the models. Only `Surl.Networking` constructs transports. `NamedPipeServerStream` with `PipeOptions.Asynchronous` is BCL.

Oracle: specification (ADR-0210, ADR-0217): Microsoft's named pipe documentation.

Tests: the real-pipe tests are marked `[OSCondition(OperatingSystems.Windows)]`. The behaviour ADR-0217 decides for Linux and macOS is tested on those platforms under the opposite condition, or refused with its text everywhere but Windows.

## Acceptance criteria

- [ ] A test marked `[OSCondition(OperatingSystems.Windows)]` binds a pipe with a random name, connects a `NamedPipeClientStream`, exchanges bytes through the `IConnection`, and closes it.
- [ ] A second bind of a name in use is a `ListenerBindException` with the `ListenerBindFailure` ADR-0217 names (a Windows test).
- [ ] The pipe's access rule admits only the current user (a Windows test reading the pipe's security).
- [ ] The behaviour off Windows is as ADR-0217 decides, tested under `[OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]`.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass on every platform, and `Surl.Networking.UnitLibrary` stays at 100% line and branch coverage (Windows-only branches measured on Windows).

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
