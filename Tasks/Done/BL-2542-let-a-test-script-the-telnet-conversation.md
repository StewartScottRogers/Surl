---
id: BL-2542
title: Let a test script the telnet conversation
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Terminal/Surl.Protocol.Telnet.UnitLibrary, Protocols/Terminal/Surl.Protocol.Telnet.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Cli.UnitLibrary, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2542 — Let a test script the telnet conversation

## Goal

A test of a device-CLI or banner-driven client can give Surl's telnet server a banner, a prompt and replies to lines,
while the default stays today's echo.

## Context

From the 2026-12-10 stand-in fitness audit: `TelnetProtocolServer` negotiates, echoes lines and ends on `quit`;
`ProtocolServerRegistrations.cs:75` passes `_ => new TelnetProtocolServer()`, so there is no store and no seed. Upstream
curl's telnet client sends what it reads from stdin and prints what it receives: measure with the pinned build that a
scripted banner and replies reach curl's output unchanged.

## Acceptance criteria

- [x] An ADR decides where the script lives (content store file or a `telnet_scripts` store) and its format.
- [x] Banner, prompt and line-to-reply rules are seedable, resettable and observable; the default is today's echo.
- [x] Byte-script tests, and a conformance test with pinned upstream curl showing a scripted reply in its output.
- [x] `--aihelp` telnet topic and example match.
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G6).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Delivered by a Sonnet lane, started 20:02 UTC. ADR-0205 (telnet store: set_banner, set_prompt, add_reply, list_script, read_lines). Measured with pinned curl 8.21.0: scripted banner, prompt and reply reach stdout unchanged (fixture scripted-conversation); a live pinned-curl test against seeded surl passes. Coverage: Telnet, Composition and Cli each 100/100 with 0 failing members.
- 2026-12-10: Doing -> Done. A test scripts the telnet banner, prompt and line replies through the telnet store (ADR-0205); pinned curl prints them unchanged
