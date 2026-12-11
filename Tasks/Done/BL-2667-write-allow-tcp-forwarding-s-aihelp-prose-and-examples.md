---
id: BL-2667
title: Write --allow-tcp-forwarding's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2665]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Ssh.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Security.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2667 — Write --allow-tcp-forwarding's --aihelp prose and examples

## Goal

`surl --aihelp ssh` explains the bastion opt-in and its destinations, and `surl --aihelp security` lists it among the loosenings with its warning.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 1. BL-2665 added the option. Check that `AiHelpExamples.Ssh.cs` is the ssh topic's examples file; if the file has another name, use it and fix this task's touches.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl has no client for a jump host, so the example shows the server line and its warning only, with no curl line. Check that `AiHelpTextTests.Answer_EveryTopicButExitCodesAndSecurity_HasAnExample` still passes.

## Acceptance criteria

- [x] The ssh topic's prose names both options (`--allow-tcp-forwarding`, `--tcp-forwarding-destination`), the destination grammar, the default (loopback) and the refusal reason codes.
- [x] The security topic lists both options with their warning texts (ADR-0051 Amendment 3 decision 5).
- [x] One example starts a bastion and shows the warning.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0051 Amendment 3 decided two options; criteria adjusted.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. --aihelp ssh prose and bastion example, security prose; coverage 0 failing, fast suite green
