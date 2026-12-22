---
id: BL-2620
title: Write --add-header's --aihelp prose and examples, a RateLimit quota among them
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2618]
touches: [Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpExamples/AiHelpExamples.Http.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2620 — Write --add-header's --aihelp prose and examples, a RateLimit quota among them

## Goal

`surl --aihelp http` explains `--add-header` and shows three things: Structured Fields on every answer, a `Content-Digest` on one file, and a RateLimit quota answered `429` past its limit, in the way ADR-0209 decided.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 3. ADR-0209 (BL-2616) says how the quota is served. BL-2618 added the option.

Every example is run by `CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows` in `Surl.Console.UnitTests`, so each must be true of the code. Use `Content-Digest` and `Repr-Digest` values of RFC 9530's form, and `RateLimit` and `RateLimit-Policy` values of draft-ietf-httpapi-ratelimit-headers' form. Write values only; the help states no verdict about any client.

## Acceptance criteria

- [x] The http topic's prose names `--add-header`, its grammar, `*`, and what ADR-0209 says it never adds.
- [x] `AiHelpExamples.Http.cs` has three examples, each with its `curl -i` line: Structured Fields, a digest on one path, and the RateLimit quota.
- [x] `AiHelpTextTests`, `AiHelpExamplesTests` and `CommandLineRunnerAiHelpTests` pass, `dotnet build -warnaserror` is clean, and the fast tests pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: ADR-0209 decided: the RateLimit quota is routes with `times` plus a 429 route (ADR-0201 amendment decision 8) and --add-header only adds the static fixed RateLimit-Policy; prose says it never adds framing, connection, authentication, Set-Cookie, Content-Type/Encoding/Range fields and never computes a digest.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. surl --aihelp http explains --add-header and shows Structured Fields, Content-Digest and RateLimit quota examples
