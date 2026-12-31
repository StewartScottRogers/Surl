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
completed: 2026-12-24
---
# BL-3012 — Stop cancelling a named pipe connection's read and then reading it again, or show that the pipe allows it

## Goal

No server cancels a read of a named pipe connection and then reads it again, unless .NET's `PipeStream` is shown to allow that.

## Context

Found by BL-3011. A `--named-pipe` connection is a `StreamConnection` over a `NamedPipeServerStream` (`NamedPipeConnectionListener`), so a server that stops waiting for a client on one (a limit, then the lingering close) cancels a pipe read and reads again. dotnet/runtime v10.0.16 `PipeStreamConformanceTests` sets `UsableAfterCanceledReads => false`; no harm has been observed, and none was looked for. `UncancelledReadStream` (BL-3011) may serve, but a pending overlapped read may hold the pipe's handle open past disposal, so check that the client still sees the close.

## Acceptance criteria

- [x] A test or .NET's documentation shows what a `PipeStream` read does after a cancelled one, and the Notes record it.
- [x] If it is not safe, no server cancels a read of a named pipe and then reads it again, with a test that failed first, and the client still sees the connection close.

## Notes

Found 2026-12-24.

- Documented: nothing on Microsoft Learn says a `PipeStream` may be read after a cancelled read, and dotnet/runtime v10.0.16 `PipeStreamConformanceTests` sets `UsableAfterCanceledReads => false`.
- Observed: a throwaway experiment on .NET 10.0.16, Windows 11 and Linux (`mcr.microsoft.com/dotnet/sdk:10.0`), over `NamedPipeServerStream`: a read cancelled before any byte lost nothing, and three runs of 100,000 bytes each, with reads cancelled while the client was writing (176 cancelled reads on Windows, 545 on Linux), received every byte in order. Disposing the server end with a read still pending ended the client's stream on both, with what was written before it.
- Decided by Claude under Stewart's delegation: observed safe is not documented safe, as in BL-3011. `NamedPipeConnectionListener` reads each accepted instance through `UncancelledReadStream`, TLS over a pipe included, so no pipe read is cancelled. No other connection reads or closes differently.
- The test that failed first is `NamedPipeCancelledReadTests.ReadAsync_Cancelled_CancelsNothingOnThePipeAndTheNextReadGetsTheBytes`, over an in-memory stream through `NamedPipeConnectionListener.ConnectionOver` (`NamedPipeServerStream` is sealed, so its token cannot be watched). The client still seeing the close, and TLS over a pipe, are Windows-only tests in the same class.
- macOS was not run by hand; the listener refuses every platform but Windows.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. No server cancels a named pipe read: the listener keeps the read for the next call, and closing still ends the client's stream.
