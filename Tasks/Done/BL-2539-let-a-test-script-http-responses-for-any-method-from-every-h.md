---
id: BL-2539
title: Let a test script HTTP responses for any method from every host
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api, Application/Surl.Mcp.UnitLibrary, Application/Surl.Control.UnitLibrary, Application/Surl.Cli.UnitLibrary, Documentation/Planning/Decisions]
requirement: none
created: 2026-12-10
completed: 2026-12-10
---
# BL-2539 — Let a test script HTTP responses for any method from every host

## Goal

A test can make Surl answer `POST /orders` with `201 {"id":1}` (any method, any path pattern) from the command line,
`Surl.Api`, the control endpoint and surl-mcp, and read back the request body it received — the REST and webhook fake
that is the commonest stand-in use.

## Context

From the 2026-12-10 stand-in fitness audit: `HttpRequestAnswerer.cs:30, :274` answer POST, PATCH, DELETE, OPTIONS and
TRACE with 405 plus `Allow`; PUT works only with uploads on; a fault `error` rule chooses only a status. The audit did
not account for `Surl.Api`'s response override hook (`ResponseOverrideHook.cs`, `AddOverride`, ADR-0124): first find
what it already does (which methods reach it, whether it can answer a 405-bound method, whether the body is captured in
the recording) and what is missing for non-.NET hosts. Design before building: it departs from "what curl can ask"
only in what the server answers, and must stay off unless asked (secure by default).

## Acceptance criteria

- [x] The Log records what the response override hook already covers and the gap, from the code.
- [x] An ADR (or ADR-0124 amendment), decided under Stewart's delegation, defines the scripted-response model: where it
      lives (a seedable, resettable `routes` store or the override hook made data), matching rules, precedence against
      faults and the content store, and how the request body is read back.
- [x] It works from `--seed` or an option, `Surl.Api`, the control endpoint and surl-mcp, with a test on each; the
      default behaviour with no script is unchanged (existing tests pass untouched).
- [x] `--aihelp` facts, topic text and an example exist for any new option or operation (completeness tests pass).
- [x] `Measure-CodeQuality.ps1 -Library` reports 0 failing members for each library changed (measured separately).

## Notes

- Large: split into parts with `task-board.ps1 split` if the design shows more than one run of work.

## Log

- 2026-12-10: Created by the coordinator from the stand-in fitness audit (gap G1).
- 2026-12-10: Backlog -> Doing.
- 2026-12-10: What the response override hook covers (read from source): `Surl.Api`'s `AddOverride` (`ResponseOverrideHook`, ADR-0124 decision 5) is a .NET callback asked at fault points (for HTTP the command stage, after the login and before the content store, for every method, so a POST can be reached) and answers a `SurlFault`, which is turned into a fault rule through `--fault`'s reader: it can choose only an error status (ADR-0186 text or a `body=` text), a delay or a drop. Missing: a success answer, a body or headers of the test's choosing, reaching it from `surl`, the control endpoint or `surl-mcp`, and any read-back of a request body (the recording keeps wire bytes only with recording on). `HttpRequestAnswerer` answered POST, PATCH, DELETE, OPTIONS and TRACE `405` with `Allow`, PUT only under `--allow-uploads`.
- 2026-12-10: Design in ADR-0201 (and an ADR-0124 amendment): a `routes` store (`add_route`, `list_routes`, `read_requests`) reached by every host through the generic store operations, first matching route answers after login, faults and the upload limit and before the content store, off unless a route is added, request bodies kept (1 MiB, newest 1000) and read back. One focused run, so no split.
- 2026-12-10: Built: `ScriptedHttpResponses`, `ScriptedHttpRoute`, `ScriptedHttpRequest`, `CappedCaptureStream` and `HttpRequestAnswerer.ScriptedResponses.cs` in Surl.Protocol.Http.UnitLibrary (HTTP/1.x, h2, h2c, HTTP/3); `ScriptedResponseStoreRegistration` and `ComposedProtocolServices.RegisterScriptedResponses` in Surl.Composition; the `--aihelp http` paragraph and example. Tests: Http (book, answerer, stream), Composition (store, `--seed`, control target), Api (store operation, reset, `--seed`), Mcp. Measure-CodeQuality: Surl.Protocol.Http.UnitLibrary 100/100, 0 failing; Surl.Composition.UnitLibrary 0 failing; Surl.Cli.UnitLibrary 0 failing.
- 2026-12-10: Deviation to report: the store joins every instance that serves `http` or `https`, so four existing tests that pinned the exact list of held stores for an http instance gained the `routes` name (`Amqp0ExchangeStoreTests`, `Mqtt5SessionStoreTests`, `ComposedStoresTests` two tests) and the `http` examples pin in `AiHelpExamplesTests` gained one entry; no behaviour with no route changed.
- 2026-12-10: Doing -> Done. A test scripts HTTP answers for any method through the routes store from --seed, Surl.Api, the control endpoint and surl-mcp, and reads request bodies back (ADR-0201)
