---
id: BL-2539
title: Let a test script HTTP responses for any method from every host
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api, Application/Surl.Mcp.UnitLibrary, Application/Surl.Control.UnitLibrary, Application/Surl.Cli.UnitLibrary, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed:
---
# BL-2539 — Let a test script HTTP responses for any method from every host

## Goal

A test can make Surl answer `POST /orders` with `201 {"id":1}` (any method, any path pattern) from the command line,
`Surl.Api`, the control endpoint and surl-mcp, and read back the request body it received — the REST and webhook fake
that is the commonest stand-in use.

## Context

From the 2026-12-10 stand-in fitness audit: `HttpRequestAnswerer.cs:30, :274` answer POST, PATCH, DELETE, OPTIONS and
TRACE with 405 plus `Allow`; PUT works only with uploads on; a fault `error` rule chooses only a status. The audit did
not account for `Surl.Api`'s response override hook (`ResponseOverrideHook.cs`, `AddOverride`, ADR-0124): first find
what it already does (which methods reach it, whether it can answer a 405-bound method, whether the body is captured in
the recording) and what is missing for non-.NET hosts. Design before building: it departs from "what curl can ask"
only in what the server answers, and must stay off unless asked (secure by default).

## Acceptance criteria

- [ ] The Log records what the response override hook already covers and the gap, from the code.
- [ ] An ADR (or ADR-0124 amendment), decided under Stewart's delegation, defines the scripted-response model: where it
      lives (a seedable, resettable `routes` store or the override hook made data), matching rules, precedence against
      faults and the content store, and how the request body is read back.
- [ ] It works from `--seed` or an option, `Surl.Api`, the control endpoint and surl-mcp, with a test on each; the
      default behaviour with no script is unchanged (existing tests pass untouched).
- [ ] `--aihelp` facts, topic text and an example exist for any new option or operation (completeness tests pass).
- [ ] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Notes

- Large: split into parts with `task-board.ps1 split` if the design shows more than one run of work.

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G1).
- 2026-12-10: Backlog -> Doing.
