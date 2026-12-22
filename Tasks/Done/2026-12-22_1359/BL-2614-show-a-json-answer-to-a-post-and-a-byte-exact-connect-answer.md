---
id: BL-2614
title: Show a JSON answer to a POST and a byte-exact Connect answer in surl --aihelp http
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2611, BL-2613]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Testing.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2614 — Show a JSON answer to a POST and a byte-exact Connect answer in surl --aihelp http

## Goal

An agent that reads `surl --aihelp http` learns how to answer a GraphQL or JSON-RPC POST with JSON, and a Connect call with exact bytes. `surl --aihelp testing` names `SurlServerOptions.Seeds` and `start_server`'s `seeds`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2. The report's author did not find the routes store ("Surl.Api has response overrides for this, but surl and surl-mcp do not"), so the help has to show it plainly.

`AiHelpExamples.Http.cs` already has "For a test: make every POST /orders answer 201". Add these examples:
- a JSON answer (`content_type=application/json`) to `POST /graphql`;
- a `body_base64` answer with `content_type=application/connect+proto`;
- a quota: a route with `times=2` and `RateLimit` headers, then a `429` route.

`CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` (`Surl.Console.UnitTests`) runs every example, so each one must be true of the code as it is.

## Acceptance criteria

- [x] `surl --aihelp http` shows the three examples above, each with the curl line that exercises it (`curl --json ...`, `curl --data-binary @call.bin -H "Content-Type: application/connect+proto" ...`).
- [x] The http topic's prose names `add_route`'s `body`, `body_base64`, `content_type`, `headers` and `times`, and says that `read_requests` reads back what was posted.
- [x] The testing topic's prose names `SurlServerOptions.Seeds` and `start_server`'s `seeds`.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2609 decided: the Connect example is `body_base64` in a `--seed` item, so its bytes fit about 3 KiB (item limit 4096 characters); `;` and line feeds in a header value are written `%3B` and `%0A` in a seed item; the quota example is in ADR-0201's amendment, decision 8; there is no `body_file`.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. surl --aihelp http shows a JSON POST answer, a byte-exact Connect answer and a RateLimit quota; testing names Seeds and seeds
