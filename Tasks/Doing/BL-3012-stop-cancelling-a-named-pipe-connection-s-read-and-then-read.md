---
id: BL-3012
title: Stop cancelling a named pipe connection's read and then reading it again, or show that the pipe allows it
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Foundation/Surl.Networking.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3012 — Stop cancelling a named pipe connection's read and then reading it again, or show that the pipe allows it

## Goal

No server cancels a read of a named pipe connection and then reads it again, unless .NET's `PipeStream` is shown to allow that.

## Context

Found by BL-3011. A `--named-pipe` connection is a `StreamConnection` over a `NamedPipeServerStream` (`NamedPipeConnectionListener`), so a server that stops waiting for a client on one (a limit, then the lingering close) cancels a pipe read and reads again. dotnet/runtime v10.0.16 `PipeStreamConformanceTests` sets `UsableAfterCanceledReads => false`; no harm has been observed, and none was looked for. `UncancelledReadStream` (BL-3011) may serve, but a pending overlapped read may hold the pipe's handle open past disposal, so check that the client still sees the close.

## Acceptance criteria

- [ ] A test or .NET's documentation shows what a `PipeStream` read does after a cancelled one, and the Notes record it.
- [ ] If it is not safe, no server cancels a read of a named pipe and then reads it again, with a test that failed first, and the client still sees the connection close.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
