---
id: BL-3105
title: Add the Encrypted Client Hello options
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-3100]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.UnitTests/CommandLineParserTests.cs, Application/Surl.Cli.Help.UnitTests/HelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/AiHelpFactsTests.cs, Application/Surl.Mcp.UnitLibrary/CommandLinePathMembers.cs, Application/Surl.Cli.UnitTests/EchOptionTests.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Tls.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.EchOptions.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.EchOptions.cs]
requirement: none
created: 2026-12-30
completed:
---
# BL-3105 — Add the Encrypted Client Hello options

## Goal

`surl` parses the ECH options ADR-0240 names, and its help, AI help and manual describe them.

## Context

Part of BL-3089. Parsing and help only; BL-3106 wires them. A key file option is a local path, so it goes in
`CommandLinePathMembers.PathMembers` (`Surl.Mcp`) to stay inside the MCP root. A throwaway option is a `testing` option
with an `Explanation` (`AiHelpFactsTests` pins that set). Add no `AiHelpExamples` entry that needs the behaviour. Manual
section: `ManualText.EchOptions.cs`.

## Acceptance criteria

- [ ] `EchOptionTests` covers each option on the command line and in a `-K` file, and each refused combination ADR-0240 names.
- [ ] `--help`, `--aihelp` and the manual describe each option, including how a client gets the `ECHConfigList`.
- [ ] `CommandLinePathMembersTests` passes with the key file among the path members.
- [ ] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
