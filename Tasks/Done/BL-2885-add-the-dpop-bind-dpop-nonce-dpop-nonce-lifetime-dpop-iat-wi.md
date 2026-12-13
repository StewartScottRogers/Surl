---
id: BL-2885
title: Add the --dpop-bind, --dpop-nonce, --dpop-nonce-lifetime, --dpop-iat-window, --dpop-alg and --dpop-seed options
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2741]
touches: [Application/Surl.Cli.UnitLibrary/DpopOptionReader.cs, Application/Surl.Cli.UnitLibrary/CommandLineOptions.cs, Application/Surl.Cli.UnitLibrary/SurlCommandLine.cs, Application/Surl.Composition.UnitLibrary/DpopComposition.cs, Application/Surl.Cli.UnitTests/DpopRequiredOptionTests.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2885 — Add the --dpop-bind, --dpop-nonce, --dpop-nonce-lifetime, --dpop-iat-window, --dpop-alg and --dpop-seed options

## Goal

`surl --user :t0ken --dpop-required --dpop-nonce --dpop-seed 7 ...` demands a server nonce, and `--dpop-bind`, `--dpop-nonce-lifetime`, `--dpop-iat-window` and `--dpop-alg` shape what the proof checker takes (ADR-0223 decision 2).

## Context

ADR-0223 decision 2 fixes the grammar and refusals; BL-2741 built `--dpop-required`, BL-2889 and BL-2823 the nonce source reset and the `dpop` store. This task adds the other six options and composes them.

## Acceptance criteria

- [x] Each option is read with its range and refusals, tested in `DpopShapingOptionTests` (exit codes and texts).
- [x] The composed requirement carries them: algorithms, `iat` window, bound thumbprints, nonce source and seed; `use_dpop_nonce` is tested end to end (first request asked for a nonce, the retry served, a stale nonce asked again) in `SurlServerCompositionTests.DpopOptions.cs`.
- [x] `--dpop-seed` writes its warning and has an `Explanation`; the `auth` and `http` `--aihelp` prose is updated, `AiHelpFactsTests` and `AiHelpTextTests` pass, and the CLAUDE.md files name the options.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and Surl.Cli, Surl.Composition, Surl.Cli.Help and Surl.Mcp.UnitLibrary measure 100% line and branch.

## Notes

Coverage measured: all four 100/100 (line/branch). Follow-up filed: BL-2906 (Surl.Api members). `--dpop-seed` is also in the `security` category (as every other seed loosening), so it appears on that page. BL-2889 handed over: also test `use_dpop_nonce` end to end (first request asked for a nonce, the retry served, a stale nonce asked again) through the new option, and update the `auth` and `http` `--aihelp` prose, whose `auth` paragraph still says "this option sets no nonce, so surl sends none".

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl takes --dpop-bind, --dpop-nonce, --dpop-nonce-lifetime, --dpop-iat-window, --dpop-alg and --dpop-seed; use_dpop_nonce works end to end; Cli, Composition, Cli.Help, Mcp 100/100
