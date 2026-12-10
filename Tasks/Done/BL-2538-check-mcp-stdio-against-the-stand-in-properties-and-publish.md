---
id: BL-2538
title: Check mcp+stdio against the stand-in properties and publish its exchanges
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.McpServing.UnitLibrary/McpStdioSession.cs, Protocols/Http/Surl.McpServing.UnitTests, Application/Surl.Composition.UnitLibrary/McpStdioComposition.cs, Application/Surl.Composition.UnitTests, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2538 — Check mcp+stdio against the stand-in properties and publish its exchanges

## Goal

A test hosting MCP over standard input and output observes its exchanges on the event stream like every other scheme,
and knows from the docs which stand-in properties `mcp+stdio` has.

## Context

From the 2026-12-10 stand-in fitness audit (documentation only, unverified in code): the Composition `CLAUDE.md` says
`mcp+stdio` is never served through the engine, is refused beside `--fault` and `--control`, and only logs.

## Acceptance criteria

- [x] The Log records, from the code, which of the seven stand-in properties `mcp+stdio` meets.
- [x] Each request/response exchange over stdio publishes the exchange events a TCP `mcp` exchange does; a test over
      in-memory streams shows it.
- [x] Whether faults apply to `mcp+stdio` is decided and recorded (ADR amendment), and the refusal beside `--fault`
      is kept or lifted to match.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G9).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Verified in code. Before: `McpStdioComposition.ServeAsync` built its content store with no event publisher, so
  nothing was published. Stand-in properties of `mcp+stdio` now: embeddable yes (in-memory streams, no static state);
  composable no (sole listen URL, ADR-0111 decision 5; shares only the content store); observable yes when a host passes an
  `ISurlEventPublisher` (the `surl` program passes none: nobody can subscribe to its own pipe); controllable no (no store
  control); fault-injectable no, decided: `--fault` and `--control` stay refused (ADR-0162 amendment 1); deterministic yes
  (injected `TimeProvider`, no randomness); open for extension and configuration as data yes.
- 2026-12-10: Delivered. The session is one exchange, as a TCP `mcp` connection is (the engine's exchange is the
  connection, not each message): `ExchangeStartedEvent`, `ExchangeBytesEvent` per chunk through the engine's own
  `EventPublishingExchangeLog` (made public, with `SilentExchangeLog`), the tools' `StoreChangedEvent`s carrying the exchange
  ID (`McpStdioSession.RunAsync` `exchangeId`), `ExchangeEndedEvent`. Tests: `McpStdioExchangeEventsTests`,
  `McpStdioSessionTests`. Refusal texts, `--aihelp` prose, FR-060 and the Composition `CLAUDE.md` updated. Measured, all 0
  failing: McpServer, Composition, Core, Output, Cli libraries.
- 2026-12-10: Doing -> Done. mcp+stdio publishes its session as one exchange on a host-given event publisher; faults stay refused (ADR-0162 amendment 1)
