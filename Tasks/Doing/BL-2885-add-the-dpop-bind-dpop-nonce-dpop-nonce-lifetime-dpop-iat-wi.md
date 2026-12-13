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
completed:
---
# BL-2885 — Add the --dpop-bind, --dpop-nonce, --dpop-nonce-lifetime, --dpop-iat-window, --dpop-alg and --dpop-seed options

## Goal

<!-- One sentence: the observable outcome once this task is done. -->

## Context

<!-- Why this matters, and where to start: requirement IDs, ADRs, projects, files, upstream curl links with the curl version. -->

## Acceptance criteria

- [ ] <!-- A statement someone else can check from the repository without asking a question. -->

## Notes

BL-2889 handed over: also test `use_dpop_nonce` end to end (first request asked for a nonce, the retry served, a stale nonce asked again) through the new option, and update the `auth` and `http` `--aihelp` prose, whose `auth` paragraph still says "this option sets no nonce, so surl sends none".

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
