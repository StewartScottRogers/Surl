# ADR-0196 — A QUIC closing period never holds a stop past the shutdown grace

- **Status:** Accepted
- **Date:** 2026-12-02
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-02, in BL-2209.
- **Builds on:** [ADR-0082](ADR-0082-how-surl-serves-http-3-over-quic.md) Amendment 6,
  [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md) Amendment 4.
- **Amends:** ADR-0082 Amendment 6 decision 3 ("Server stop ends at once"), which the code does not do.
- **Acted on by:** BL-2311, then BL-2312, BL-2313 and BL-2314.

## Context

Read from source on 2026-12-02; nothing was run, and no byte a server sends changes, so there is nothing of upstream
curl's to measure (ADR-0003).

- `ServingEngine.ServeUntilCancelledAsync` stops the listeners, then `InFlightExchanges.WaitForAllAsync` waits the
  shutdown grace (`ServingEngine.DefaultShutdownGracePeriod`, five seconds) for every exchange to end, and only then
  cancels the exchanges' `ShutdownToken` and waits for the rest.
- Stopping the listeners does not end a QUIC flow. `ServingEngine.Datagrams` hands each flow to its server and the
  flow lives until that server's `ServeAsync` returns.
- `Http3ProtocolServer`, `WebTransportProtocolServer` and `DnsOverQuicProtocolServer` pass `QuicDatagramFlowServer`
  a token that they cancel only when the exchange is cancelled while `HasStarted` is false. Once serving, an exchange
  cancelled by shutdown makes the application send `GOAWAY` / `CONNECTION_CLOSE`, the connection enters its closing
  state, and `QuicDatagramFlowLoop` holds the flow for `QuicServerConnection.ClosingPeriodProbeTimeouts` (3) probe
  timeouts. A probe timeout in the application space includes the client's `max_ack_delay`, which a client may set up
  to 16383 ms, so a stop could hold for about 3 x (PTO + 16.4 s) after the grace: Amendment 6 decision 3 is not met.

## Decisions

1. **The longest a closing period may hold a stop is none.** For HTTP/3, WebTransport and DNS over QUIC alike, once an
   exchange's `ShutdownToken` is cancelled and the connection has closed, the flow ends at once, in the closing or
   draining state. A stop then takes at most the shutdown grace plus the time to send the one `CONNECTION_CLOSE`;
   the grace itself is unchanged and also bounds a client that holds an open connection.
2. **The close is still sent first.** The shutdown token does not stop a connection that is still open: the loop must
   send `CONNECTION_CLOSE` (RFC 9000 section 10.2 allows discarding the state afterwards) before it returns.
3. **Other cancellations keep their closing period.** A limit cancellation (`--max-time` and the like) leaves
   `ShutdownToken` uncancelled, so the state is held as ADR-0082 Amendment 6 decisions 1 and 2 say; if shutdown
   arrives during it, decision 1 ends it.
4. **Where.** `QuicDatagramFlowServer.ServeAsync` takes an optional second token (the closing-state end token);
   each server passes `context.ShutdownToken`. Existing callers and tests behave as before.
5. **Stopping the listeners does not end such a flow, and need not:** the grace plus decision 1 is the bound.

## What a test sees (stand-in)

A test that stops an instance (`Surl.Api` stop, or Ctrl+C) with a QUIC client connected waits at most the shutdown
grace (five seconds by default, on the instance's `TimeProvider`) and then the stop returns; it never waits out a
closing period, whatever `max_ack_delay` the client set. Until the work below is built, the stop can take longer by the
closing period.

## Work

BL-2311 (`Surl.Quic`: the token), then BL-2312 (`Surl.Protocol.Http`), BL-2313 (WebTransport) and BL-2314 (DNS over
QUIC): one library each. ADR-0006 Amendment 4's "What a test sees" row ("Shutdown does not shorten it") is true until
they land and is then updated by the last of them.
