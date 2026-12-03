---
id: BL-2344
title: Correct the ranges and 404 body statements in surl --aihelp http
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Application/Surl.Cli.UnitLibrary, Application/Surl.Cli.UnitTests]
requirement: none
created: 2026-12-03
completed: 2026-12-03
---
# BL-2344 — Correct the ranges and 404 body statements in surl --aihelp http

## Goal

`surl --aihelp http` says what the HTTP server does today: several ranges are answered `206 Partial Content` as `multipart/byteranges`, and a 404's body is the bytes the server actually sends, not "an empty body".

## Context

Audit 2026-12-03 (HEAD a5f4b331f). `Application/Surl.Cli.UnitLibrary/AiHelpProse.cs`, `["http"]` topic:
- line 191: "Several ranges, another unit and a malformed `Range` are ignored and the whole file is served 200". BL-888 (ADR-0133 Amendment 1, line 97: "Several ranges are answered `206` as `multipart/byteranges`") changed that; `HttpRequestAnswerer.cs` around line 392 builds the multipart answer. Another unit and a malformed `Range` are still ignored; check `If-Range` and the 416 rule for several ranges in the code and ADR-0133 and state them as they are.
- line 194: "A missing path, a refused path and a directory are answered 404 Not Found with an empty body". The audit measured a 14-byte body, `404 Not Found\n`; confirm from the code and an existing test in `Surl.Protocol.Http.UnitTests` which body, `Content-Type` and `Content-Length` each of the three gets, and state that.

Root `CLAUDE.md`: behaviour an `AiHelpProse` paragraph describes changes with it, and
`CommandLineRunnerAiHelpTests.RunAsync_EveryAiHelpExample_WritesWhatTheExampleShows`
(`Application/Surl.Console.UnitTests`) must still pass. This task changes prose only, no behaviour.
If `--manual` or `--help` text in `Surl.Cli.UnitLibrary` repeats either claim, correct it too.

## Acceptance criteria

- [x] `AiHelpProse.cs`'s `http` topic says several ranges get `206` with `multipart/byteranges` (and how a set with no satisfiable range is answered), and no longer says they are ignored.
- [x] It states the 404 body as the code sends it (expected `404 Not Found\n`, 14 bytes, with its `Content-Type`), and no "empty body" claim for 404 remains.
- [x] `grep -n "empty body" Application/Surl.Cli.UnitLibrary/*.cs` shows no remaining claim about a 404 body, and none about several ranges being ignored.
- [x] Any test in `Surl.Cli.UnitTests` pinning the changed sentences is updated; `dotnet test Application/Surl.Cli.UnitTests` and `dotnet test Application/Surl.Console.UnitTests --filter "FullyQualifiedName~AiHelp"` pass.

## Notes

- Delivered by `align-and-document`; only the `http` topic in `AiHelpProse.cs` changed. No test pinned the old sentences.
- Several ranges: `206` `multipart/byteranges`; unsatisfiable ones dropped, `416` when none is left; overlapping or touching ones merged; more than 100 ignored (`HttpRangeSelection.cs`).
- The 416 and 412 "empty body" claims were false too (ADR-0186) and were corrected, since the grep criterion covers them.
- 404 is `text/plain; charset=utf-8`, `Content-Length: 14`, `404 Not Found\n`; HEAD sends the head only (`HttpProtocolServerTests.cs`).
- Verify: build 0 warnings, format clean, 83 test assemblies passed. `Surl.Cli.UnitTests` 2065 passed; `Surl.Console.UnitTests` AiHelp filter 83 passed.
- Follow-up: BL-2346 (HTTP server names, notes and ADR-0133).

## Log

- 2026-12-03: Created.
- 2026-12-03: Backlog -> Doing.
- 2026-12-03: Doing -> Done. surl --aihelp http states the multipart/byteranges answer and the real 404, 412 and 416 bodies
