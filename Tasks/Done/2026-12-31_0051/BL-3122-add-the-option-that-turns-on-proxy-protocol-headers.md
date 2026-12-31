---
id: BL-3122
title: Add the option that turns on PROXY protocol headers
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3119]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/CommandLineParserTests.cs, Application/Surl.Cli.Help.UnitTests/HelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpFactsTests.cs, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs, Application/Surl.Cli.UnitTests/ProxyProtocolOptionTests.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.LooseningOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.LooseningOptions.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3122 — Add the option that turns on PROXY protocol headers

## Goal

`surl` parses the PROXY protocol option ADR-0239 names, and its help, AI help and manual describe it.

## Context

Part of BL-3088. Parsing and help only; BL-3098 wires it. Add the row to `CommandLineOptions.cs`, the member to
`SurlCommandLine.cs`, and classify it in `Surl.Mcp`'s `CommandLinePathMembers.cs`. `Surl.Cli.Help.UnitTests` pins option
lists (`HelpTextTests`, `AiHelpFactsTests`, `AiHelpTextTests`). Add no `AiHelpExamples` entry that needs the behaviour.
Pattern: `allow-tcp-forwarding`.

## Acceptance criteria

- [x] `ProxyProtocolOptionTests` shows the option off by default and on when given, on the command line and in a `-K` file.
- [x] `--help`, `--aihelp` and the manual list it in the categories ADR-0239 gives, saying it trusts the address a peer claims.
- [x] `CommandLinePathMembersTests` passes.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- `--haproxy-protocol` is parsed and described; nothing acts on it until BL-3098, which also writes the warning and
  rewrites the help, AI help, manual and the Surl.Cli CLAUDE.md row that say it is not acted on.
- Fast suite: 42420 passed, 0 failed, 13 skipped. Coverage: 0 failing members in Surl.Cli, Surl.Cli.Help and Surl.Mcp.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. surl parses --haproxy-protocol and its help, AI help and manual describe it as not yet acted on; BL-3098 wires it.
