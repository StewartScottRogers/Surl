---
id: BL-3116
title: Add the option that lets a peer make links
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3108, BL-3109]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/CommandLineParserTests.cs, Application/Surl.Cli.Help.UnitTests/HelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpFactsTests.cs, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs, Application/Surl.Cli.UnitTests/PeerLinksOptionTests.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.LooseningOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.LooseningOptions.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3116 — Add the option that lets a peer make links

## Goal

`surl` parses the links option ADR-0242 names (and any ADR-0241 names), and its help, AI help and manual describe it.

## Context

Part of BL-3090. Parsing and help only; BL-3117 wires it. A widening option: `security` category, in the set
`AiHelpFactsTests` pins, in `AiHelpProse.Security.cs` and the manual's loosening section. Classify it in `Surl.Mcp`'s
`CommandLinePathMembers.cs`. Update any `ssh` prose that says links are refused.

## Acceptance criteria

- [x] `PeerLinksOptionTests` shows the option off by default and on when given, on the command line and in a `-K` file.
- [x] `--help`, `--aihelp` and the manual describe it in the categories the ADR gives.
- [x] `CommandLinePathMembersTests` passes.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `--allow-peer-links`, categories `security` and `ssh`, not in the short list; ADR-0241 names no option.
- The AI help (security and ssh) and the manual's LOOSENING OPTIONS say surl reads it and does not act on it yet; BL-3117 rewrites those.
- Coverage of `Surl.Cli`, `Surl.Cli.Help` and `Surl.Mcp` unit libraries measured: 0 failing members.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. surl parses --allow-peer-links and its help, AI help and manual describe it; BL-3117 wires it
