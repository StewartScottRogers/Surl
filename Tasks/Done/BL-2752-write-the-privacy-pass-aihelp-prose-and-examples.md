---
id: BL-2752
title: Write the Privacy Pass --aihelp prose and examples
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2750, BL-2743]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Auth.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2752 — Write the Privacy Pass --aihelp prose and examples

## Goal

The `--aihelp` topic ADR-0224 names (planning: `auth`) explains the issuer and origin options:
- the challenge;
- the token type;
- the spent-token rule;
- where the key comes from.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. BL-2750 added the options.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. Upstream curl has no `--privacy-pass`, so the example shows upstream curl getting the `401` challenge. If ADR-0224 chooses a topic other than `auth`, change this task's touches to that topic's files before starting. This task depends on BL-2743 only because both edit the auth topic's files.

## Acceptance criteria

- [x] The prose names the options, the challenge, the token type, the spent-token rule and the key source.
- [x] One example shows a chosen path answered with the challenge.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

Auth topic gains one paragraph (challenge, token type 2, spent-once rule, key sources; no store or events) and two examples (a prefix path answered with the challenge; a token key with no path refused). Upstream curl has no Privacy Pass client, so only `curl -i` of the challenge is shown. Cli.Help.UnitLibrary measured 100% line, 100% branch.

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0224 (BL-2745): the topic is `auth` (confirmed); the example runs an issuer and a chosen path and shows upstream curl getting the `401` challenge; the prose names the seven options, the challenge fields (path-derived `redemption_context`), token type 2, spent once with the 100,000 cap, the key sources, `mint_token`, and that type 1 is BL-2812.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. auth topic explains the Privacy Pass options, challenge, type 2, spent-once rule and key sources, with two verified examples
