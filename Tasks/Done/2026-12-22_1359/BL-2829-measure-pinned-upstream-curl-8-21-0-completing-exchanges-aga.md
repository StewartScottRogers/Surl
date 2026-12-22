---
id: BL-2829
title: Measure pinned upstream curl 8.21.0 completing exchanges against surl's interim responses over HTTP/1.1, HTTP/2 and HTTP/3
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2827, BL-2824]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlReadsSurlInterimResponsesTests.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http2StreamAnswerWriter.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/Http3StreamAnswerWriter.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/Http2StreamAnswerWriterTests.cs, Protocols/Http/Surl.Protocol.Http.UnitTests/Http3StreamAnswerWriterTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2829 — Measure pinned upstream curl 8.21.0 completing exchanges against surl's interim responses over HTTP/1.1, HTTP/2 and HTTP/3

## Goal

An `Integration` test class shows pinned upstream curl 8.21.0 completing a `GET` against a live in-process `surl` whose scripted route sends interim (1xx) responses before the final `200`. Each case shows curl's exit code and what it prints. There are two cases, one `104` and a `103` then a `104`, on HTTP/1.1, HTTP/2 and HTTP/3.

## Context

BL-2816 (Done) wrote the interim responses from RFC 9110, 9113 and 9114 without measuring upstream curl, which breaks the standing rule (root `CLAUDE.md`, "Decisions"; ADR-0003). BL-2824 measured HTTP/1.1 with `Record-CurlExchange.ps1`. That recorder cannot serve HTTP/2 or HTTP/3, so this task drives the real server. BL-2827 lets a test seed such a route: `--seed 'routes:add_route;...'`, with the argument name and grammar from BL-2825's amendment to ADR-0201.

The builds, all pinned in `UpstreamCurlBuilds.json` and all curl 8.21.0:
- HTTP/1.1: the win-x64 reference build (Schannel, SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`).
- HTTP/2 and HTTP/3 on Windows: the static 8.21.0 build that ADR-0081 decision 1 and ADR-0082 name (SHA-256 `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648`; its `--version` lists HTTP2 and HTTP3).
- Linux and macOS: the reference builds.

Copy the start-up, build choice and Inconclusive-when-absent pattern from `Conformance/Surl.Conformance.UnitTests/UpstreamCurlFetchesFromSurlOverHttp2Tests.cs` and `UpstreamCurlFetchesFromSurlOverHttp3Tests.cs`. Never use the Curl port, whether as a client or as evidence (ADR-0003).

The cases, each `curl -sS -i` on a seeded `GET` route:
- HTTP/1.1 on `http`;
- HTTP/2 by `--http2-prior-knowledge` on `http`;
- HTTP/3 by `--http3-only` on `https` with the certificate pattern of the HTTP/3 tests.

Each version runs twice: once with a `104` carrying `Upload-Draft-Interop-Version: 6`, and once with a `103` carrying `Link: </style.css>; rel=preload` followed by that `104`. Pin what curl actually printed and its exit code. If curl rejects or mis-reads Surl's interim responses on HTTP/2 or HTTP/3, fix `Http2StreamAnswerWriter` or `Http3StreamAnswerWriter`. Name the RFC section in Notes, and add a fast test in the writer's test class that pins the corrected frames. If the HTTP/1.1 output differs from BL-2824's fixtures, BL-2824's fixtures are the measured bytes: record the difference in Notes and file a task.

Stand-in: this is the cross-check that a test which seeds interim responses over `--seed` gets a working exchange on every HTTP version. No store, event or fault changes.

## Acceptance criteria

- [x] `Conformance/Surl.Conformance.UnitTests/UpstreamCurlReadsSurlInterimResponsesTests.cs` holds six `[TestCategory("Integration")]` cases (three versions, two cases each). Each passes on Windows with the pinned builds present and is Inconclusive without them.
- [x] Each case asserts curl's exit code, the HTTP version it spoke (`%{http_version}` or the `-i` status line), each interim head curl printed in order, and the final `200` body.
- [x] Any divergence fixed in `Http2StreamAnswerWriter` or `Http3StreamAnswerWriter` has a fast test in `Http2StreamAnswerWriterTests` or `Http3StreamAnswerWriterTests` and a line in Notes. If none diverged, Notes says so.
- [x] This task's Notes give the curl version string and the SHA-256 of each build that ran.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and if a writer changed, `Surl.Protocol.Http.UnitLibrary` stays at 100% line and branch coverage.

## Notes

- Measured 2026-12-12 on Windows with `UpstreamCurlReadsSurlInterimResponsesTests` (6 cases, all passed). No divergence: pinned curl exited 0 with empty stderr on every case, printed each interim head in order, then the final `200` and `hello`, so `Http2StreamAnswerWriter` and `Http3StreamAnswerWriter` needed no change and no coverage figure changed.
- HTTP/1.1 ran the win-x64 reference build, `curl 8.21.0 (x86_64-w64-mingw32) libcurl/8.21.0 Schannel ...`, SHA-256 `0E773709C3A44DB47B88B71351D902027682ED87C3BD3821009E454BACCA8778`. Output: `HTTP/1.1 103 Early Hints` / `HTTP/1.1 104 Upload Resumption Supported` heads with their fields, then `HTTP/1.1 200 OK`.
- HTTP/2 (`--http2-prior-knowledge` on `http`) and HTTP/3 (`--http3-only` on `https`) ran the static build, `curl 8.21.0 (x86_64-w64-mingw32) libcurl/8.21.0 OpenSSL/4.0.1 ... nghttp2/1.69.0 ngtcp2/1.23.0 nghttp3/1.16.0`, SHA-256 `589C8E4D297B4831C82ADF0261FC1CA57CE59D663B91B4106D2EE7DFF3972648`. Output: `HTTP/2 103 ` or `HTTP/3 103 ` (empty reason, as the version has none) with lower-cased fields (`link: </style.css>; rel=preload`, `upload-draft-interop-version: 6`), then `HTTP/N 200 `. Linux and macOS use their reference builds (HTTP2 and HTTP3 in their features list); not run here.
- RFC sections: 9110 15.2, 9113 8.1, 9114 4.1.
## Log

- 2026-12-11: Created.
- 2026-12-12: BL-2825's ADR-0201 amendment fixes the design: argument `interim` (Text; status line then Name: value lines, blank line between responses; 100-199 except 101; at most 8 responses, 16 fields, 8192 characters; connection and framing fields refused; none to HTTP/1.0). Read it before starting.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. Pinned upstream curl 8.21.0 completes interim-response exchanges over HTTP/1.1, HTTP/2 and HTTP/3; no writer defect
