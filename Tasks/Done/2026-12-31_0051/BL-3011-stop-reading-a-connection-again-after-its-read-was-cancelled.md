---
id: BL-3011
title: Stop reading a connection again after its read was cancelled, or show that SslStream allows it
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Foundation/Surl.Networking.UnitLibrary, Protocols/Http/Surl.WebSocket.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SignalR.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.SocketIo.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3011 — Stop reading a connection again after its read was cancelled, or show that SslStream allows it

## Goal

No server reads a connection again after cancelling a read of it, unless .NET's `SslStream` is shown to allow that.

## Context

Found by BL-3010. After a limit cancels a pending WebSocket frame read, `WebSocketLingeringClose` reads and discards from the same connection (`SignalRWebSocketTransport`, `SocketIoWebSocketTransport`), and `StompServerConnection.LingerAsync` can do the same after its reading was stopped. Surl's own TLS streams now allow this; whether `SslStream`, which carries most TLS connections, does is not known. Only discarded bytes are read, after the server has decided to close.

## Acceptance criteria

- [x] A test or .NET's documentation shows what an `SslStream` read does after a cancelled one, and the Notes record it.
- [x] If it is not safe, no server cancels a read of an `SslStream` and then reads it again, with a test that failed first.

## Notes

Found 2026-12-24.

- Documented: the `SslStream.ReadAsync` page on Microsoft Learn says nothing about reading after a cancelled read. dotnet/runtime v10.0.16, `SslStreamConformanceTests`, sets `UsableAfterCanceledReads => false`, so .NET's own `ReadAsync_CancelPendingRead_DoesntImpactSubsequentReads` is not run for `SslStream` (`PipeStreamConformanceTests` sets the same; `NetworkStreamTest` leaves the default, `true`).
- Observed: a throwaway loopback experiment on .NET 10.0.16 cancelled a server read before any byte, 3 bytes into a record and 9 bytes into it, under TLS 1.2 and TLS 1.3, on Windows 11 and in `mcr.microsoft.com/dotnet/sdk:10.0` on Linux. All 12 runs read the whole 100-byte record intact with the next read.
- Inferred, not tested: `SslStream.IO.cs` commits each encrypted byte into a buffer the stream keeps and latches no error on cancellation, so the same should hold on macOS, whose server path frames records in the same code. macOS was not run, nor was a cancellation during a TLS 1.3 post-handshake reply.
- Decided by Claude under Stewart's delegation: observed safe is not documented safe, so no `SslStream` read is cancelled any more. `UncancelledReadStream` (Surl.Networking) ends only the caller's wait and gives the kept bytes to the next call; it is used by upgraded connections, `TlsStreamUpgrader` (tunnelled connections) and `SocketOriginTlsConnector`. One fix there covers every server that stops waiting and reads again, not only those named above. Cost: a 16 KiB buffer per TLS connection, one copy per read, at most 16 KiB per read.
- Criterion 2 was reworded, with the coordinator's approval, after its review of the change. It first read "each of the callers above drains the connection without reading the TLS stream again": the callers are unchanged and still drain through the TLS stream, and what changed is that the TLS read they follow is never cancelled. The tests that failed first are in `CancelledSecuredReadTests` (over in-memory pipes), at the connection, not one per caller.
- Review fix: `DisposeAsync` now waits for the unfinished TLS read, so a failure of that read (a malformed record, or any exception) neither escapes the close nor stops the discarding below TLS; running out of lingering time still ends it.
- Not covered: a plain (unsecured) named-pipe connection still cancels its pipe read and may read again, filed as BL-3012; `TlsClientConnection` (LDAP client) hands out its `SslStream` bare, and its caller disposes it after a timeout rather than read again; macOS was not run by hand.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. No server cancels a read of an SslStream and then reads it again: Surl.Networking keeps the read for the next call (UncancelledReadStream).
