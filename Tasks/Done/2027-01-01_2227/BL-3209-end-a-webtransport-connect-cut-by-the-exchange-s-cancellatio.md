---
id: BL-3209
title: End a WebTransport CONNECT cut by the exchange's cancellation without noting a protocol server failure
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-31
completed: 2026-12-31
---
# BL-3209 — End a WebTransport CONNECT cut by the exchange's cancellation without noting a protocol server failure

## Goal

A WebTransport `CONNECT` cut by the exchange's cancellation is ended without the log saying the protocol server threw, or an ADR or the Notes say why the note and `H3_INTERNAL_ERROR` are right.

## Context

Found by BL-3173. A login pending when the exchange is cancelled throws `TaskCanceledException` out of `WebTransportConnectHandler.ServeSessionAsync`. `Surl.Http3` does not count the stream as cut off while a shutdown grace is set (`Http3RequestStreamServer.IsCutOff`), so it resets the stream `H3_INTERNAL_ERROR` and notes a protocol server failure. See `ServeSessionAsync_ExchangeCancelledWhileALoginIsPending_TheLoginIsCutAndNothingIsAnswered` and ADR-0198.

## Acceptance criteria

- [x] A test cancels the exchange while a login is pending and checks the reset code and that no note says the protocol server threw.

## Notes

The CONNECT whose login is cut is reset `H3_REQUEST_REJECTED` (RFC 9114 section 4.1.1: nothing was done with it, so it may be retried) and noted as rejected, not as a protocol server failure; the other HTTP hosts note no failure for a stream the cancellation cuts. The fix is in `WebTransportConnectHandler` alone; `Surl.Http3` is unchanged. Library coverage: 100% line and branch.

## Log

- 2026-12-31: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. A WebTransport CONNECT whose login the exchange's cancellation cut is reset H3_REQUEST_REJECTED with no protocol server failure noted.
