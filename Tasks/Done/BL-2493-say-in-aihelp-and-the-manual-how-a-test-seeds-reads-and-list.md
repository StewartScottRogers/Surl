---
id: BL-2493
title: Say in --aihelp and the manual how a test seeds, reads and lists any registered store
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2485, BL-2487, BL-2489, BL-2496, BL-2497]
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2493 — Say in --aihelp and the manual how a test seeds, reads and lists any registered store

## Goal

`surl --aihelp` and `surl --manual` tell an agent how to list, seed, read and list any registered store through the
store-seed option and `-K`, the control endpoint's generic routes and the generic `surl-mcp` tools, as built.

## Context

ADR-0200 decision 5, ADR-0046 (`--aihelp`). Text lives in `Application/Surl.Cli.UnitLibrary/AiHelpProse.cs` (the
`control` topic and the topic ADR-0200 names for stores), `AiHelpExamples` (an example of the seed option), and the
manual text beside them. BL-2288 is the model: it added the chosen-stores text. Every behaviour the prose states must
match BL-2485, BL-2487, BL-2488 and BL-2489 as merged. Read their tests, not this task, for exact names.
`CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` runs each example.

## Acceptance criteria

- [x] `surl --aihelp control` names the generic listing and operation routes with one example request each, the status codes of their refusals, and the `change` filter of `GET /v1/events` (BL-2496).
- [x] The `testing` topic (ADR-0200 adds no new topic) states the seed option's item grammar, that seeds apply before any listener binds, the exit code of a refused seed, and names the generic `surl-mcp` tools.
- [x] `AiHelpExamples` has a seed-option example, and `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` passes.
- [x] `AiHelpTextTests` and the manual tests pass, with pinned texts updated only where this task adds text.
- [x] `dotnet build Application/Surl.Cli.UnitLibrary -warnaserror` is clean, fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- No upstream curl measurement applies.
- Stand-in: an agent learns the generic store surface from `surl --aihelp` alone.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): the seed option's topic is `testing` (its only category) and the routes' topic is `control`; ADR-0200 adds no topic, so the pinned topic list stays; the BL-2496 and BL-2497 `change` filters belong in the same text.
- 2026-12-09: Reviewed for parallelism (coordinator request 2026-12-09): added BL-2496 and BL-2497 to depends-on, because the Log line above puts their `change` filters in this text and it must describe them as merged; criterion 1 names the control filter. Touches unchanged (`Surl.Cli`); BL-2488, the other `Surl.Cli` task, is already in Doing and done before this starts.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. surl --aihelp testing and control and the manual say how a test seeds (--seed), reads and lists stores, with examples
