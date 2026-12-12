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
completed: 2026-12-12
---
# BL-2868 — Refuse out-of-space as a --fault rule for scheme masque

## Goal

`--fault "out-of-space;scheme=masque"` is refused at the command line, as ADR-0216 decision 6 item 4 says.

## Context

Found by BL-2796: the MASQUE proxy has no store, so an `out-of-space` rule never matches at a point it asks, but the CLI accepts the rule silently (`ConfiguredFaultReader` has no per-scheme kind check; `FaultReplyShapes` only checks `error` replies). ADR-0216 says it is refused for `masque`.

## Acceptance criteria

- [x] `--fault "out-of-space;scheme=masque"` fails with a message naming the scheme, and other schemes still accept `out-of-space` (tests in `CommandLineParserFaultTests`).

## Notes

Done: `KindsRefusedByScheme` in `ConfiguredFaultReader` is a scheme-to-kinds table (one row, `masque` -> `out-of-space`); refusal `option --fault: kind out-of-space does not apply to scheme masque` (exit 2, try-help line), also for `listener=masque://...`. Measured Surl.Cli.UnitLibrary: line 100%, branch 100%, worst CRAP 10, CA1502 ok. The `--fault` help and `--aihelp` text list no per-scheme kinds, so no help change.

Same gap, not fixed (the table makes each a one-line row once confirmed): schemes whose servers have no store-write point accept `out-of-space` silently, likely `webtransport`, `http-proxy`, `https-proxy`, `socks4`, `socks4a`, `socks5`, `socks5h`, `dns`, `telnet`, `grpc`/`grpcs` and `rtsp`; each needs checking against its server (BL-2868 follow-up).

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. masque refuses out-of-space via a scheme-to-kinds table; Cli 100/100 measured
