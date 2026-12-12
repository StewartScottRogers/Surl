---
id: BL-2696
title: Write --named-pipe's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2694]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.ListenUrls.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2696 — Write --named-pipe's --aihelp prose and examples

## Goal

`surl --aihelp listen-urls` explains `--named-pipe`: its grammar, what it pairs with, its Windows scope as ADR-0217 decides, and who may connect.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 8. BL-2694 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` on every platform. An example that only works on Windows needs an `AiHelpExamplePrecondition`, as other platform-bound examples use, or must show the refusal on other platforms. Upstream curl has no named-pipe client, so the example shows the server line only.

## Acceptance criteria

- [x] The listen-urls prose names the option, its pairing, its platform scope and its access rule.
- [x] One example serves HTTP on a pipe, valid on every platform the examples run on.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Checked against the code as it is now (2026-12-12); BL-2838/BL-2839 delivered it (ADR-0217 amendment 2).
- Prose: `AiHelpProse.ListenUrls.cs` `--named-pipe` paragraph names the option, grammar, pairing (one listen URL, stream schemes, not with --unix-socket), Windows scope (exit 45 elsewhere), current-user-only access rule, Surl.Api members.
- Example: `AiHelpExamples.Surl.cs` "Serve HTTP on a Windows named pipe" (runs over the fake listener factory on every platform) and "A named pipe and a Unix socket together"; both run in `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`.
- `AiHelpTextTests`, `AiHelpExamplesTests`, `CommandLineRunnerAiHelpTests` pass in the whole fast suite.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Delivered by BL-2838..2847; criteria checked and cited in Notes
