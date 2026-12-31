---
id: BL-3202
title: Rewrite the help once surl acts on --haproxy-protocol
priority: Low
assignee: Claude
pipeline: direct
depends-on: [BL-3098]
touches: [Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Cli.UnitLibrary/CLAUDE.md, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs, Application/Surl.Cli.Help.UnitLibrary/ManualText/ManualText.LooseningOptions.cs, Application/Surl.Cli.Help.UnitTests/HelpTextTests.cs, Application/Surl.Cli.Help.UnitTests/ManualTextTests/ManualTextTests.LooseningOptions.cs]
requirement: none
created: 2026-12-30
completed: 2026-12-30
---
# BL-3202 — Rewrite the help once surl acts on --haproxy-protocol

## Goal

The help, AI help, manual and comments say what `surl` does with `--haproxy-protocol` once BL-3098 has wired it.

## Context

BL-3122 described the option as read and not acted on (ADR-0239); BL-3098 makes that false. The short description,
the `Explanation`, the `SurlCommandLine.HaproxyProtocol` comment, the `security` AI help paragraph, the manual's
LOOSENING OPTIONS paragraph and the Surl.Cli `CLAUDE.md` row all say it. ADR-0239 decision 1 gives the warning text.

## Acceptance criteria

- [x] No help text or comment says `--haproxy-protocol` is not acted on, and the tests that pin those texts pass.
- [x] The help says that with the option on every connection must start with the header and the claimed address is believed.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- Done inside BL-3098, whose wiring would otherwise have left these texts false.

## Log

- 2026-12-30: Created.
- 2026-12-30: Backlog -> Doing.
- 2026-12-30: Doing -> Done. Rewritten inside BL-3098: the help, AI help, manual and comments say what --haproxy-protocol does.
