# ADR-0237 — The shutdown grace period is an option

- **Status:** Accepted
- **Date:** 2026-12-28
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-28,
  in BL-3075.
- **Amends:** [ADR-0006](ADR-0006-hardening-for-internet-facing-use.md)'s options, by one;
  [ADR-0021](ADR-0021-a-lingering-close-for-every-tcp-connection.md): a stop may end the
  lingering close early; [ADR-0117](ADR-0117-how-the-webtransport-server-answers-webtransport.md) decision 6:
  the WebTransport drain is no longer than this period.

## Context

A stopping server waits up to 5 seconds (`ServingEngine.DefaultShutdownGracePeriod`) for open
exchanges, then cancels them. A connection a client keeps alive is an open exchange, so disposing a
`Surl.Api` server beside a pooled `HttpClient` takes about 5 to 7 seconds. A test suite that starts
hundreds of servers pays that every time.

## Decision

1. `--shutdown-grace <seconds>` sets the period: 0 to 2147483.647, a fraction allowed, read as the
   other `<seconds>` options are. A bad value is exit 2 with `expected a proper numerical parameter`.
   The default is 5, so nothing changes without it. Upstream curl 8.21.0 has no option of this name.
2. `SurlServerOptions.ShutdownGracePeriod` is `TimeSpan?`: null is the default, `TimeSpan.Zero`
   cancels at once, and any negative duration, `Timeout.InfiniteTimeSpan` included, is misuse. A
   stop with no end is not offered.
3. 0 means zero, not "no limit" as it does for the limits: the value of waiting is what 0 turns off.
4. After cancelling, the engine waits the same period once more, then cancels
   `IConnection.EndLingeringCloseWhenCancelled`'s token, so a client that never half-closes is not
   waited for. The FIN is still sent first. The default period exceeds the 2-second lingering close,
   so by default nothing changes; with 0 the close is cut at once. A client still sending may then
   see a reset instead of the last bytes.
5. Farewells that need no wait (HTTP/2 `GOAWAY`, QUIC `CONNECTION_CLOSE`) are sent as before. An
   exchange that finished keeps its events and stored changes; one cut off is noted as cancelled at
   shutdown.
6. The WebTransport server's own drain (`WT_DRAIN_SESSION` to `WT_CLOSE_SESSION`) is the shorter of
   its 5 seconds and this period.
7. An idle connection with no request in progress still counts as open. Changing that is not this
   decision.

## Consequences

- `surl-mcp` takes the option in `arguments`, like the other server-wide options.
- A connection a server opens to an origin (the proxy, SOCKS) keeps its own lingering close of up to
  2 seconds.
