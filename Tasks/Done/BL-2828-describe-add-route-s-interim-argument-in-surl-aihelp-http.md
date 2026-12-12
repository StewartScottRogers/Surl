---
id: BL-2828
title: Describe add_route's interim argument in surl --aihelp http
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2827]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2828 — Describe add_route's interim argument in surl --aihelp http

## Goal

`surl --aihelp http` tells an agent how to make a scripted route send interim (1xx) responses, such as `103 Early Hints` or `104`, before its answer. It shows one runnable example.

## Context

BL-2825's amendment to ADR-0201 fixes the argument's name, grammar and limits. BL-2827 added it to `add_route`. The `http` topic's prose is in `Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs`. The paragraph at line 18 lists every `add_route` argument (`method`, `path`, `status`, `body`, `body_base64`, `content_type`, `headers`, `times`, `keep_on_reset`), and the new argument joins that list in the same style. The line 19 paragraph is the recipes paragraph, and it says how a `--seed` item encodes a line feed (`%0A`) and `;` (`%3B`). Use the same encoding for the new argument if the amendment's grammar needs it.

Examples are in `Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs`. Root `CLAUDE.md` ("`surl --aihelp` is how an agent learns the command line") says each example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` (in `Surl.Console.UnitTests`). Add one example: `surl` with a `--seed 'routes:add_route;...'` that gives a `GET` route a `103` with a `Link` field, then the curl line `curl -sS -i <url>`. Stand-in angle: this is how a test of an Early Hints client gets its server.

This is help text only: no option, store or behaviour changes.

## Acceptance criteria

- [x] The `add_route` paragraph in `AiHelpProse.Http.cs` names the new argument and states its grammar, its status range, its limit and that HTTP/1.0 requests get none, as the ADR-0201 amendment says.
- [x] `AiHelpExamples.Http.cs` has one example that seeds a route with a `103` interim response and shows the curl line.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, and every page stays within the width `HelpLayoutTests` enforces.
- [x] `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-12: BL-2825's ADR-0201 amendment fixes the design: argument `interim` (Text; status line then Name: value lines, blank line between responses; 100-199 except 101; at most 8 responses, 16 fields, 8192 characters; connection and framing fields refused; none to HTTP/1.0). Read it before starting.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. surl --aihelp http describes add_route's interim argument and runs a 103 Early Hints example
