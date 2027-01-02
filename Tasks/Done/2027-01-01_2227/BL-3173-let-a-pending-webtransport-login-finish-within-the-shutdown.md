---
id: BL-3173
title: Let a pending WebTransport login finish within the shutdown grace, as the other hosts do
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests]
requirement: none
created: 2026-12-30
completed: 2026-12-31
---
# BL-3173 — Let a pending WebTransport login finish within the shutdown grace, as the other hosts do

## Goal

A WebTransport server shutting down with a grace period lets a login already being judged finish within it.

## Context

Found by BL-3127 by reading the code, with no test: a login pending when the shutdown drain starts is now cut at once and the log would show the stream reset on a cancellation error. First write a test that shows whether the other hosts really differ; if they do not, close this with that finding.

## Acceptance criteria

- [x] A test shows a login pending at drain start is answered within the grace, with a test-side timeout, or the Notes say why this is not so for any host.

## Notes

- Not so for any host: they do not differ. Every HTTP host judges a login with `ExchangeContext.CancellationToken` (HTTP/1.x, HTTP/2 and HTTP/3 in `HttpRequestAnswerer`, WebSocket, gRPC, MASQUE, WebTransport). The serving engine cancels that token at shutdown only after its own grace (`InFlightExchanges.WaitForAllAsync`), so a login pending when the stop begins has that grace everywhere, and is cut in every host when it ends.
- WebTransport's further five-second drain starts at that cancellation; it serves what is already accepted. Letting a login run on into it would give WebTransport more than the other hosts have, so no production code changed.
- `ServeSessionAsync_ExchangeCancelledWhileALoginIsPending_TheLoginIsCutAndNothingIsAnswered` pins it. It also showed one real difference: WebTransport resets the cut CONNECT `H3_INTERNAL_ERROR` and notes that the protocol server threw `TaskCanceledException`, which the other hosts do not. Filed as a follow-up.
- No production code changed, so no coverage was measured.

## Log

- 2026-12-30: Created.
- 2026-12-31: Backlog -> Doing.
- 2026-12-31: Doing -> Done. No host differs: each cuts a pending login only when the exchange is cancelled, after the engine's shutdown grace; pinned by a test, follow-up BL-3209.
