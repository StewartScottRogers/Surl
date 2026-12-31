---
id: BL-3010
title: Keep a partly read TLS record when a read is cancelled
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Cryptography/Surl.Tls13Stream.UnitLibrary, Cryptography/Surl.Tls13Stream.UnitTests, Cryptography/Surl.TlsSrp.UnitLibrary, Cryptography/Surl.TlsSrp.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3010 — Keep a partly read TLS record when a read is cancelled

## Goal

A read cancelled inside a TLS record loses no byte: the next read of the same stream carries on with that record.

## Context

Curl confirmed on 2026-12-25 that its own TLS layers lost a partly read record when a read was cancelled (found by BL-2994). Reading Surl's code shows the same shape: `Tls13RecordReader.ReadAsync` and `FillAsync` keep the header, the body and how much is filled in locals, and so does `TlsRecordReader.ReadAsync`. What the port does is only the hint of where to look, not evidence about Surl (ADR-0003).

Not known: whether anything in Surl cancels a read and then reads the same stream again, for example an idle or poll timeout, a race between a client's bytes and a server push, or a WebSocket or MASQUE relay. If nothing does, no client was ever harmed, and the Notes must say so. `SslStream` is .NET's own and not in scope, but a caller that reuses one after a cancelled read is a fault to file.

## Acceptance criteria

- [x] For each of the two readers, tests that failed before the fix cancel a read inside the header and inside the body, then read the whole record.
- [x] The Notes say which places in Surl cancel a read and go on using the stream, or that none do and how that was checked.
- [x] Changed libraries have 100% line and branch coverage, measured before this box is ticked.

## Notes

- Both readers lost a partly read record on a cancelled read. They now keep the header, the body and the fill count in
  fields, so the next read carries on. RFC 8446 section 5.1 and RFC 5246 section 6.2 make the stream a run of records, so a
  dropped byte puts every later one out of step.
- Above the readers, a read's own answers were written under the read's cancellation token: the fatal alert (both stacks;
  the cancellation then replaced the fault), the KeyUpdate answer (lost, though RFC 8446 section 4.6.3 requires it before
  more data), the `close_notify` answer and TLS 1.2's `no_renegotiation`. A cancellation now ends the wait, not the write.
  The TLS 1.2 stream's alerts after the handshake also take the write lock now.
- Cancelling a *write* part way still leaves a stream unusable (its sequence number is spent), as with any TLS stream.
- Who cancels a read and reads again: after a limit cancels a pending WebSocket frame read, `WebSocketLingeringClose`
  reads and discards (`SignalRWebSocketTransport`, `SocketIoWebSocketTransport`), and `StompServerConnection.LingerAsync`
  can after its reading was stopped. These can run over `Tls13ServerStream` or `TlsSrpStream`. All only discard, after the
  server has decided to close, so no client lost data; a record cut in two could at most have ended that lingering with a
  TLS fault. `StreamConnection`'s peek and watch never cancel the read they start, and its own lingering close drains the
  raw transport. `SslStream` behaviour after a cancelled read is not examined here: BL-3011.
  Checked by searching production code for linked and timed cancellation sources and reading each read they cover; this
  was a reading of the code, not a run.
- Tests: 7 in `Tls13ServerStreamCancelledReadTests` and 4 in `Surl.TlsSrp.UnitTests` failed before the fix.
- Coverage: each library by its own test project, 100% line and branch.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Doing -> Done. Both TLS record readers keep a partly read record, and a read's own answers are not dropped by cancelling it
