---
id: BL-2702
title: Write the virtual machine socket option's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2700, BL-2696]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.ListenUrls.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.ListenUrls.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2702 — Write the virtual machine socket option's --aihelp prose and examples

## Goal

`surl --aihelp listen-urls` explains the VM socket option: both families, the platforms each runs on, who may connect, and the Hyper-V service registration that `surl` never does itself.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. BL-2700 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` on every platform. An example that needs a VM must show what `surl` writes without one: the refusal, or the bind failure. Upstream curl has no client for this transport.

## Acceptance criteria

- [ ] The listen-urls prose names the option, both grammars, the platform scope and the access rule.
- [ ] One example is valid on every platform the examples run on.
- [ ] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
