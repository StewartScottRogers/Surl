# ADR-0162 — `mcp+stdio:` stays outside the event stream and fault rules, and refuses `--fault` and `--control`

- **Status:** Accepted
- **Date:** 2026-11-15
- **Decided by:** Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-11-15, in BL-1155.
- **Builds on:** [ADR-0111](ADR-0111-how-the-mcp-server-answers-mcp-mcps-and-mcp-stdio.md) decision 5,
  [ADR-0124](ADR-0124-surl-is-a-stand-in-for-tests.md) decisions 1 and 4.
- **Acted on by:** BL-1191.

## Context

`McpStdioComposition.ServeAsync` runs `McpStdioSession.RunAsync` over a content store directly. There is no
`ServingEngine`, so no exchange events, no `ExchangeContext.Faults`, and no `ComposedServing` stream, store
control or control endpoint. Every other scheme has all of them (ADR-0124 decisions 1 and 4).

## Decision

### 1. mcp+stdio does not publish on the event stream

The session is the process's own standard input and output. Whoever drives it is the parent process that
spawned `surl`, and it already sees every byte it sends and receives; an event stream would repeat that to the
same party. There is also no second observer to serve: the stream's other subscribers (`Surl.Api` recording,
`Surl.Mcp`, the control endpoint) are hosts that start servers, and none of them can reach a server living on
another process's standard input and output.

A test that wants an MCP server it can observe and fault uses `mcp:` or `mcps:` on a network listener, which the
serving engine already publishes and faults, from `surl`, `Surl.Api` or `Surl.Mcp`.

### 2. mcp+stdio honours no fault rules

Delay, drop and chosen-error faults act on a connection the engine owns. Standard input and output is one
process-owned session with no listener, account or path to scope a rule to; the test that wants a broken MCP
peer simply writes the broken bytes or closes the pipe itself. Faults stay a property of the serving engine.

### 3. `--fault` and `--control` are refused beside mcp+stdio

Today both are accepted and silently ignored, which lies to a test that asked for them. `FindRefusal` returns
`FailedInit` (2) for `--fault` and for `--control` with a line starting `mcp+stdio:` that names the option. This
matches decision 5 of ADR-0111, which already refuses every other listen URL beside `mcp+stdio:`, so `--control`
could not have had anything to control. Nothing widens; defaults keep today's behaviour for command lines that
used neither.

## Consequences

- FR-060 says in one clause that `mcp+stdio:` is outside the stream.
- BL-1191 builds decision 3.

## Alternatives rejected

- **Publish the session as one exchange on a composed stream.** It would need a serving engine around a
  transport that has no listener, and its only reader would be the process that already holds the pipe.
- **Accept and ignore the options.** Silent, so a fault test passes without the fault ever being applied.

## Amendment 1 (2026-12-10, BL-2538): the session is published when a host gives an event publisher; faults stay refused

Decided by Claude under Stewart's delegation (root `CLAUDE.md`, "Decisions"), 2026-12-10, in BL-2538.

Decision 1 said there is no second observer for a session on standard input and output. That holds for the `surl`
program, but not for a test that serves the session itself over in-memory streams through
`McpStdioComposition.ServeAsync`: it is a stand-in a test wants to observe (ADR-0124; the stand-in rule of the root
`CLAUDE.md`). Decision 1 is amended:

- `ServeAsync` takes an optional `ISurlEventPublisher` (none publishes nothing, as before). Given one, the session is
  one exchange, as a connection to a network `mcp` listener is: an `ExchangeStartedEvent` (listen URL `mcp+stdio:`,
  scheme `mcp+stdio`, client `standard streams`), an `ExchangeBytesEvent` for each chunk read (`Received`) or written
  (`Sent`), the `StoreChangedEvent`s its tools make carrying the exchange's ID, and an `ExchangeEndedEvent` with the byte
  counts. The bytes go through the engine's own `EventPublishingExchangeLog`, so a chunk is published exactly as it is
  for a connection, and the content store is composed over the same publisher.
- The `surl` program passes none: nobody can subscribe to a process's own pipe, so decision 1's reasoning stands there.
- `Surl.Api` and `Surl.Mcp` still do not start `mcp+stdio:`; a test that wants it over `Surl.Api` uses `mcp:`.

Decisions 2 and 3 stand: faults are not applied to `mcp+stdio:`, and `--fault` and `--control` stay refused with
`FailedInit` (2). A fault is scoped to a listener, account or path the serving engine owns, and `mcp+stdio:` has none;
accepting the option would let a fault test pass without the fault applying. The refusal texts now say "outside the
serving engine" instead of "outside the event stream". A test that wants a faulty MCP peer over standard streams writes
the broken bytes itself, or uses `mcp:` with `--fault`.

The seven stand-in properties of `mcp+stdio:` after this amendment: embeddable (yes, over in-memory streams, no static
state); composable (no: it is the sole listen URL, ADR-0111 decision 5, and shares only the content store);
observable (yes, with a publisher); controllable (no store control: the store is the session's own); fault-injectable
(no, decided above); deterministic (yes: the `TimeProvider` is injected and the session draws no randomness); open for
extension and configuration as data (its tools come from the McpServer's registry and its options from the one command
line, the `-K` file and `Surl.Api`'s options model).
