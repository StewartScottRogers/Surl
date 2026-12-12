---
id: BL-2743
title: Write --dpop-required's --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2741, BL-2639]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Auth.cs]
requirement: none
created: 2026-12-11
completed:
---
# BL-2743 — Write --dpop-required's --aihelp prose and examples

## Goal

`surl --aihelp auth` explains `--dpop-required`:
- the scheme and the proof's checks;
- the `401` answers;
- the nonce form;
- that remembered proofs are cleared on reset.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 17. BL-2741 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Pinned upstream curl 8.21.0 has no `--dpop`, so the example shows the refusal of a Bearer token (`curl --oauth2-bearer t0ken ...` answered `401` with `WWW-Authenticate: DPoP error="invalid_token"`), which needs no proof. This task depends on BL-2639 only because both edit the auth topic's files.

## Acceptance criteria

- [ ] The prose names the option, the checks, the error answers and the nonce form.
- [ ] One example shows a Bearer token refused under `--dpop-required`.
- [ ] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
