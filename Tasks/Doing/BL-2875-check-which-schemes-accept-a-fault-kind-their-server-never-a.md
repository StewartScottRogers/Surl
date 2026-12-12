---
id: BL-2875
title: Check which schemes accept a --fault kind their server never applies, and refuse each in ConfiguredFaultReader's table
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/ConfiguredFaultReader.cs, Application/Surl.Cli.UnitTests/CommandLineParserFaultTests.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2875 — Check which schemes accept a --fault kind their server never applies, and refuse each in ConfiguredFaultReader's table

## Goal

`surl --fault` refuses, at parse time with exit 2, every combination of a fault kind and a scheme whose server never applies that kind, so a test author is never left with a rule that silently does nothing.

## Context

BL-2868 (2026-12-12, 00e99dfee) added `ConfiguredFaultReader.KindsRefusedByScheme`, a table from a scheme to the fault kinds it never applies, with one row: `masque` to `out-of-space`. Its Notes list schemes that probably accept `out-of-space` and never apply it, because their servers have no store write: `webtransport`, `http-proxy`, `https-proxy`, `socks4`, `socks4a`, `socks5`, `socks5h`, `dns`, `telnet`, `grpc`, `grpcs` and `rtsp`. Nobody has checked that list against the servers, and other kinds (`refuse-login` on a scheme with no login, a reply shape on a scheme with no replies) may have the same gap.

## Acceptance criteria

- [ ] For each registered scheme and each fault kind, the task's Notes record whether the scheme's server asks the fault plan for that kind, citing the code (the call site, or its absence).
- [ ] Every combination the server never applies has a row in `KindsRefusedByScheme`, and a `CommandLineParserFaultTests` row proves its refusal text and exit 2.
- [ ] No combination a server does apply is refused, proven by a test over the accepted combinations.
- [ ] If `--aihelp` describes which kinds a scheme supports, it says the same as the table.
- [ ] `Surl.Cli.UnitLibrary` measures 100% line and branch with `Measure-CodeQuality.ps1`, CA1502 at most 10.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
