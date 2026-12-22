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
completed: 2026-12-12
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

- [x] The prose names the option, the checks, the error answers and the nonce form.
- [x] One example shows a Bearer token refused under `--dpop-required`.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

BL-2741 had written the http topic paragraph and example. BL-2743 added the auth topic paragraph (scheme, checks, invalid_token and invalid_dpop_proof answers, nonce form, no nonce sent) and a matching auth example. Clearing remembered proofs on reset and enabling nonces are not built: BL-2889.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Auth topic prose and example added; http topic prose and example were BL-2741's; Cli.Help gates met; reset and nonce follow-up BL-2889
