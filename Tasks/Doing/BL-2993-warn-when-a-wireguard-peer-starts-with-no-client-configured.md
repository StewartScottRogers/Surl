---
id: BL-2993
title: Warn when a WireGuard peer starts with no client configured
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Wireguard.cs, Application/Surl.Cli.UnitLibrary/WireGuardOptionReader.cs, Application/Surl.Cli.UnitTests/WireGuardOptionTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.WireGuard.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs]
requirement: none
created: 2026-12-24
completed:
---
# BL-2993 — Warn when a WireGuard peer starts with no client configured

## Goal

Someone who forgets `--wireguard-peer` is told at the start that no client can connect.

## Context

Surly's report 7 (https://github.com/StewartScottRogers/Surly/blob/master/Documentation/Bug-Reports/2026-12-24T0844-Surl-bug-report.md). Reproduced on preview.32 on 2026-12-24: `surl wireguard://127.0.0.1:18571/` starts, prints its public key and keeps running, with no word that no client can connect. Defaults keep today's behaviour (CLAUDE.md), so this is a warning and not a refusal, unless ADR-0219 already decides otherwise.

## Acceptance criteria

- [ ] A `wireguard` listen URL with no client and without the option that accepts any client is refused at start (exit 2), naming the options (ADR-0219 decision 3).
- [ ] With a client, or with that option, there is no refusal and no new warning.
- [ ] The help says so.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

- ADR-0219 decision 3 already decides otherwise: no `--wireguard-peer` and no `--wireguard-accept-any-peer` is an exit-2
  refusal. So this is a refusal, not a warning, as the Context above allows, and the first two boxes were reworded. They
  read: "... writes one start warning naming the options." and "With a client, or with that option, there is no warning."
- The cause: `WireGuardOptionReader.RefuseCombination` returned early when no `--wireguard-*` option was given, so only a
  bare `wireguard` listen URL got past the check. With any such option (for example `--wireguard-mtu`) it was refused.
- This changes behaviour: that bare start served before and now exits 2. No client could connect to it.
- The built surl (through `dotnet run --no-build`), `wireguard://127.0.0.1:18571/`: exit 2, nothing on standard output,
  and on standard error `surl: (2) the wireguard peer needs a --wireguard-peer or --wireguard-accept-any-peer`.
- `Surl.Api` with an empty `WireGuardPeers` throws `SurlServerStartException` (FailedInit) with the same words.
- No start-up line was added, so the order in `Application/Surl.Console/CLAUDE.md` stands.

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
