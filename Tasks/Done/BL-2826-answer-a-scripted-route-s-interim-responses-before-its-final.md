---
id: BL-2826
title: Answer a scripted route's interim responses before its final answer in ScriptedHttpResponses
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2825]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary/ScriptedHttpResponses.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/ScriptedHttpRoute.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/HttpRequestAnswerer.ScriptedResponses.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/ScriptedHttpResponsesTests.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/HttpRequestAnswererTests.ScriptedResponses.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2826 — Answer a scripted route's interim responses before its final answer in ScriptedHttpResponses

## Goal

A route in `ScriptedHttpResponses` can hold interim (1xx) responses. A request the route answers then gets them, as `HttpAnswer.InterimResponses`, before the route's final answer on every HTTP version the server speaks.

## Context

The design is BL-2825's amendment to `Documentation/Planning/Decisions/ADR-0201-a-test-scripts-http-answers-through-the-routes-store.md`. Read it first and take the argument's grammar, limits and refusals from it, not from this task. BL-2816 built the writers: `Http1AnswerWriter` in `Surl.HttpServing`, and `Http2StreamAnswerWriter` and `Http3StreamAnswerWriter` in `Surl.Protocol.Http`. Each one writes `HttpAnswer.InterimResponses` (`HttpInterimResponse(HttpStatus, fields)`) before the final head. Do not change those writers here.

Where it lands, all in `Protocols/Http/Surl.Protocol.Http.UnitLibrary`:
- `ScriptedHttpRoute.cs` (the route record) gains the interim responses as an added member, defaulting to none, so every existing route is unchanged.
- `ScriptedHttpResponses.cs` checks them in `AddRoute`, with the refusals the amendment names, each an `ArgumentException` naming the argument. Add an overload or an optional parameter; do not repurpose `Add` or `AddBytesBody`.
- `HttpRequestAnswerer.ScriptedResponses.cs` builds the `HttpAnswer` at line 69 today and sets `InterimResponses` from the route.

Stand-in: the `routes` store (ADR-0201) holds the routes. Snapshot and restore copy the route record, so they carry its interim responses with no extra code. Check this with a test. No new event kind; the store side is BL-2827. Faults still win over a route (ADR-0201 decision 4). A request a fault answers gets no interim response from the route, and a test checks it.

## Acceptance criteria

- [x] `ScriptedHttpResponsesTests` covers a route with one interim response, one with several, and each refusal the amendment names. Each refusal's message names the argument and the cause.
- [x] `HttpRequestAnswererTests.ScriptedResponses` shows the answer to a matching request carrying the route's interim responses in order, and a route without them giving `InterimResponses` empty or null as before.
- [x] A request a fault rule answers carries no interim response (test).
- [x] A snapshot and restore of the routes keeps a route's interim responses (test).
- [x] Every existing `ScriptedHttpResponsesTests` and `HttpRequestAnswererTests` test passes unchanged.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Built: `ScriptedHttpRoute.InterimResponses` (null by default); `ScriptedHttpResponses.Add` and its new overload take `IReadOnlyList<HttpInterimResponse>? interim` (limits 8 responses, 16 fields, 8192 characters; 101 and framing fields refused, each `ArgumentException` naming `interim`). The text grammar is BL-2827's. Measured: Surl.Protocol.Http.UnitLibrary 100% line, 100% branch, max complexity 10.

## Log

- 2026-12-11: Created.
- 2026-12-12: BL-2825's ADR-0201 amendment fixes the design: argument `interim` (Text; status line then Name: value lines, blank line between responses; 100-199 except 101; at most 8 responses, 16 fields, 8192 characters; connection and framing fields refused; none to HTTP/1.0). Read it before starting.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A scripted route carries interim (1xx) responses (ScriptedHttpRoute.InterimResponses, refused per ADR-0201) and ScriptedAnswer sends them before the final answer; faults win; snapshot keeps them
