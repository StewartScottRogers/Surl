---
id: BL-2868
title: Refuse out-of-space as a --fault rule for scheme masque
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/ConfiguredFaultReader.cs, Application/Surl.Cli.UnitTests/CommandLineParserFaultTests.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2868 — Refuse out-of-space as a --fault rule for scheme masque

## Goal

`--fault "out-of-space;scheme=masque"` is refused at the command line, as ADR-0216 decision 6 item 4 says.

## Context

Found by BL-2796: the MASQUE proxy has no store, so an `out-of-space` rule never matches at a point it asks, but the CLI accepts the rule silently (`ConfiguredFaultReader` has no per-scheme kind check; `FaultReplyShapes` only checks `error` replies). ADR-0216 says it is refused for `masque`.

## Acceptance criteria

- [ ] `--fault "out-of-space;scheme=masque"` fails with a message naming the scheme, and other schemes still accept `out-of-space` (tests in `CommandLineParserFaultTests`).

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
