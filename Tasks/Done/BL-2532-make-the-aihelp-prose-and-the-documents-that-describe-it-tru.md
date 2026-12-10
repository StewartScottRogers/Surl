---
id: BL-2532
title: Make the aihelp prose and the documents that describe it true of the code
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary/AiHelpProse.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests, README.md, Documentation/Product/Product-Overview.md, Documentation/Wiki/Glossary.md]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2532 — Make the aihelp prose and the documents that describe it true of the code

## Goal

An agent reading `surl --aihelp` or the root README learns what the code does: every extended server, every topic,
how DNS zones are seeded, which options loosen security and which reads need no login.

## Context

From the 2026-12-10 alignment audit (outside the store system):
1. `AiHelpProse.cs:170` (`extended`) says eighteen extended servers and omits MCP; `ExtendedProtocolServers.cs` composes
   nineteen (`Surl.Extended.Protocol.McpServer`, schemes mcp, mcps, mcp+stdio; topic `mcp` at `AiHelpProse.cs:293`).
2. `README.md:198-203` and `Product-Overview.md:785` say "five loosening options"; the `security` topic
   (`AiHelpProse.cs:413`) names twelve (adds `--az-plaintext`, `--control`, `--control-token-file`, `--fault`,
   `--gs-plaintext`, `--oci-plaintext`, `--s3-plaintext`).
3. `README.md:515`, `Product-Overview.md:831`, `Glossary.md:319`, `Surl.Cli.UnitLibrary/CLAUDE.md:190` say topics are the
   help categories plus `exit-codes` and `listen-urls`; `AiHelpTopics.cs:13-18` adds four (`control`, `exit-codes`,
   `extended`, `listen-urls`). `Glossary.md:314` lists 15 families as all of them; `HelpCategories.cs` has more.
4. `AiHelpProse.cs:148` (`dns`) says zones come only from files under `--directory`; `add_zone` (`DnsZoneStoreRegistration.cs:23`)
   seeds them in memory through `--seed`, `Surl.Api`, surl-mcp and `PUT /v1/zones/{apex}`.
10. `Product-Overview.md:784` "with no account configured every login is refused" omits that HTTP GET/HEAD, WebSocket
   upgrades and RTSP reads need no login on a scheme with no account (`README.md:160-163`).
12. `AiHelpProse.cs:107` (`control`) gives no route list, only ADR pointers.

## Acceptance criteria

- [x] Findings 1, 2, 3, 4, 10 and 12 are fixed at the places named, each checked against the code it describes.
- [x] Documents that count options, servers or topics point at `surl --aihelp <topic>` instead of repeating a count
      where a count would drift.
- [x] The `control` topic lists every route `ControlEndpoint.cs` maps (method and template), or a test pins that it names each.
- [x] Every `AiHelp*` test passes, and any test pinning changed prose is updated with the change.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Cli.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-10: Created by the coordinator from the alignment audit (findings 1, 2, 3, 4, 10, 12).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: Findings 1, 2, 3, 4, 10, 12 fixed and checked against the code; control topic pinned by ControlAiHelpRoutesTests. Cli coverage measured: 0 failing members.
- 2026-12-10: Doing -> Done. aihelp extended, dns and control topics and the docs that describe them now match the code
