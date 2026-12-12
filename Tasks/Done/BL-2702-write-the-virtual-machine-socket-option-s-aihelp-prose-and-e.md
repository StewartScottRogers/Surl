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
completed: 2026-12-12
---
# BL-2702 — Write the virtual machine socket option's --aihelp prose and examples

## Goal

`surl --aihelp listen-urls` explains the VM socket option: both families, the platforms each runs on, who may connect, and the Hyper-V service registration that `surl` never does itself.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 9. BL-2700 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` on every platform. An example that needs a VM must show what `surl` writes without one: the refusal, or the bind failure. Upstream curl has no client for this transport.

## Acceptance criteria

- [x] The listen-urls prose names the option, both grammars, the platform scope and the access rule.
- [x] One example is valid on every platform the examples run on.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Checked against the code as it is now (2026-12-12); BL-2846/BL-2847 delivered it.
- Prose: `AiHelpProse.ListenUrls.cs` `--vm-socket` paragraph names the option, both grammars, platform scope (hyperv Windows, vsock Linux, else exit 45), the access rule (any forms are loosening and warn), the GuestCommunicationServices registration snippet and that surl never writes the registry, the status line and the Api/Mcp members.
- Example: `AiHelpExamples.Surl.cs` "A VM socket and a named pipe together" (refusal, exit 2, valid on every platform; a serving example would need a VM), run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`.
- `AiHelpTextTests`, `AiHelpExamplesTests`, `CommandLineRunnerAiHelpTests` pass in the whole fast suite.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Delivered by BL-2847; criteria checked and cited in Notes
