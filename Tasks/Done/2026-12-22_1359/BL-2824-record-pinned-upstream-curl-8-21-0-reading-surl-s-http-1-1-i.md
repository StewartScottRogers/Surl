---
id: BL-2824
title: Record pinned upstream curl 8.21.0 reading Surl's HTTP/1.1 interim responses and pin Http1AnswerWriter's bytes to it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2816]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlReadsInterimResponsesOverHttp11Tests.cs, Conformance/Surl.Conformance.UnitTests/Fixtures/http1-interim-104, Conformance/Surl.Conformance.UnitTests/Fixtures/http1-interim-103-104, Conformance/Surl.Conformance.UnitTests/Fixtures/README.md, Protocols/Http/Surl.HttpServing.UnitLibrary/Http1AnswerWriter.cs, Protocols/Http/Surl.HttpServing.UnitTests/Http1AnswerWriterTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2824 — Record pinned upstream curl 8.21.0 reading Surl's HTTP/1.1 interim responses and pin Http1AnswerWriter's bytes to it

## Goal

The bytes `Http1AnswerWriter` writes for interim (1xx) responses before a final one are the bytes pinned upstream curl 8.21.0 was measured completing an exchange against, for one interim response and for several, and a fast test fails if either side drifts.

## Context

BL-2816 (Done, commit c7d167ef5) added `HttpAnswer.InterimResponses` (a list of `HttpInterimResponse(HttpStatus Status, IReadOnlyList<KeyValuePair<string,string>> Fields)` in `Protocols/Http/Surl.HttpServing.UnitLibrary/HttpInterimResponse.cs`). `Http1AnswerWriter.TrySendAsync` writes each one as an `HttpResponseHead(interim.Status)` with its fields, before the final head, and only to HTTP/1.1 requests (`InterimResponsesFor`). BL-2816's Notes say the bytes follow the `100 Continue` head and RFC 9110 section 15.2. They were never measured against upstream curl, which breaks the standing rule (root `CLAUDE.md`, "Decisions": measure upstream curl before pinning any byte Surl sends; ADR-0003). BL-2725 (resumable uploads) will be the first production sender of a `104`.

How to measure: `Record-CurlExchange.ps1` already has `-InterimResponse`. It sends that text, with the same backslash escapes as `-Response`, on each connection once the request head has arrived, then sends `-Response`. Several interim responses go in the one string, one after another. Use the win-x64 reference build pinned in `UpstreamCurlBuilds.json`: curl 8.21.0, Schannel, SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`. The script refuses any other build. Never use the Curl port (ADR-0003). HTTP/2 and HTTP/3 cannot be recorded this way, because the recorder serves only HTTP/1.x. They are measured against a live `surl` once a scripted route can carry interim responses (BL-2825 and the tasks after it).

The two cases. Take each interim response's bytes from what `Http1AnswerWriter` writes today (call `HttpResponseHead.ToBytes()` in a scratch test, or read them off `WriteAsync_InterimResponses_AreWrittenInOrderBeforeTheFinalHead`). Do not hand-type a reason phrase:
- `http1-interim-104`: one `104` with the field `Upload-Draft-Interop-Version: 6`, then a `200` with a short body;
- `http1-interim-103-104`: a `103` with `Link: </style.css>; rel=preload`, then the same `104`, then the `200`.

Record each case with `-CurlArgs '-sS','-i','<url>'`. Commit the recorder's files under `Conformance/Surl.Conformance.UnitTests/Fixtures/<case>/`. The csproj already embeds `Fixtures\*\*`, so it needs no change. Add a section to `Fixtures/README.md` in the style of the OAuth 2.0 one: build, date, arguments, and what was fed and seen.

Stand-in: no store, event or fault changes here. The fixture-checking test runs without a network.

## Acceptance criteria

- [x] `Conformance/Surl.Conformance.UnitTests/Fixtures/http1-interim-104/` and `Fixtures/http1-interim-103-104/` hold the recorder's files from the pinned reference build. `Fixtures/README.md` has a section naming the build's SHA-256, the date, the `-InterimResponse`, `-Response` and `-CurlArgs` of each case, and curl's exit code.
- [x] `UpstreamCurlReadsInterimResponsesOverHttp11Tests` (fast, no `TestCategory=Integration`) reads each case's embedded fixture. It asserts the recorded exit code. It also asserts that the recorded standard output holds what curl actually printed for each interim head (as recorded, not as assumed) and ends with the final body.
- [x] `Http1AnswerWriterTests` has one test per case. Each asserts that the bytes `Http1AnswerWriter` writes before the final head equal, byte for byte, the `-InterimResponse` text recorded in `Fixtures/README.md` (held as a constant in the test).
- [x] If curl did not exit 0 or dropped or mis-read an interim response, `Http1AnswerWriter` is fixed to write what curl completes against. The cause, with the RFC 9110 section, goes in this task's Notes, and both cases are re-recorded. If nothing diverged, Notes says so.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and `Surl.HttpServing.UnitLibrary` stays at 100% line and branch coverage.

## Notes

Measured 2026-12-11 with the pinned win-x64 curl 8.21.0 (Schannel): both cases exit 0, empty stderr, and with `-i` curl printed each interim head byte for byte as fed, then the final head and body. Nothing diverged, so `Http1AnswerWriter` is unchanged (the 103 reason phrase `Early Hints` is IANA's; Surl has no `HttpStatus` member for 103 yet, the test builds one). `Measure-CodeQuality.ps1 -Library Surl.HttpServing.UnitLibrary`: 0 failing members.

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Pinned curl 8.21.0 read one and two HTTP/1.1 interim responses (exit 0, heads printed as fed); Http1AnswerWriter's bytes pinned to the recordings, no divergence
