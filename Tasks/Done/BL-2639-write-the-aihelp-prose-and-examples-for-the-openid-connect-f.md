---
id: BL-2639
title: Write the --aihelp prose and examples for the OpenID Connect flows
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2637, BL-2830, BL-2630]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Testing.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2639 — Write the --aihelp prose and examples for the OpenID Connect flows

## Goal

`surl --aihelp auth` (or the provider topic BL-2630 added) explains:
- discovery and the JWKS;
- the code flow with PKCE;
- the device flow and its store approval;
- refresh and expiry.

`surl --aihelp testing` says how a test approves a device code and resets the `oauth2` store.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 24. BL-2637 added the options.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`. The curl lines shown are upstream curl's generic options: a `GET` of the discovery document, and the `-d grant_type=...` token requests.

## Acceptance criteria

- [x] The prose names every OpenID Connect option, each endpoint path, and the `oauth2` store operations (`approve_device` and the others ADR-0211 names).
- [x] There is one example for discovery and one for a device flow approved through the control endpoint (ADR-0211 decision 7).
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0211: a device flow is approved at the command line through the control endpoint, not `--seed` (a seed runs before any code exists); the example uses the control endpoint. The prose names the `oauth2` operations of decision 6.
- 2026-12-11: task-planner: depends on BL-2830, which composes the device authorization endpoint this task's device flow needs.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. surl --aihelp auth and testing now explain OpenID Connect discovery, JWKS, code flow with PKCE, device flow approval, refresh and the oauth2 store operations, with discovery and device examples
