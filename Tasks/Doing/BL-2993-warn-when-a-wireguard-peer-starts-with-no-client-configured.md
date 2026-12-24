---
id: BL-2993
title: Warn when a WireGuard peer starts with no client configured
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Wireguard.cs]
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

- [ ] A `wireguard` listen URL with no client and without the option that accepts any client writes one start warning naming the options.
- [ ] With a client, or with that option, there is no warning.
- [ ] The help says so.
- [ ] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
