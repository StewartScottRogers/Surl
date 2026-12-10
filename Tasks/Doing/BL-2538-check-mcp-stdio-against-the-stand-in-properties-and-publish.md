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
completed:
---
# BL-2538 — Check mcp+stdio against the stand-in properties and publish its exchanges

## Goal

A test hosting MCP over standard input and output observes its exchanges on the event stream like every other scheme,
and knows from the docs which stand-in properties `mcp+stdio` has.

## Context

From the 2026-12-10 stand-in fitness audit (documentation only, unverified in code): the Composition `CLAUDE.md` says
`mcp+stdio` is never served through the engine, is refused beside `--fault` and `--control`, and only logs.

## Acceptance criteria

- [ ] The Log records, from the code, which of the seven stand-in properties `mcp+stdio` meets.
- [ ] Each request/response exchange over stdio publishes the exchange events a TCP `mcp` exchange does; a test over
      in-memory streams shows it.
- [ ] Whether faults apply to `mcp+stdio` is decided and recorded (ADR amendment), and the refusal beside `--fault`
      is kept or lifted to match.
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G9).
- 2026-12-10: Backlog -> Doing.
