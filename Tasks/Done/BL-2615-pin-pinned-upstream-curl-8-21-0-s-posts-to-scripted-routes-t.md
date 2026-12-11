---
id: BL-2615
title: Pin pinned upstream curl 8.21.0's POSTs to scripted routes that answer JSON and binary bodies
priority: High
assignee: Claude
pipeline: feature
depends-on: [BL-2611]
touches: [Conformance/Surl.Conformance.UnitTests/UpstreamCurlPostsToSurlScriptedRoutesTests.cs]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2615 — Pin pinned upstream curl 8.21.0's POSTs to scripted routes that answer JSON and binary bodies

## Goal

An `Integration` test class proves that pinned upstream curl 8.21.0 completes three POSTs against `surl` routes and gets back the scripted status and exact body: a GraphQL JSON POST, a Connect binary POST, and an OTLP-shaped `POST /v1/traces`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 2.

Oracle: upstream curl. The reference build is pinned in `UpstreamCurlBuilds.json` (win-x64, `C:\Program Files\Git\mingw64\bin\curl.exe`, SHA-256 0E773709...8778; the HTTP/2 cases use the static 8.21.0 build, ADR-0081). Its `--help all`, read 2026-12-11, has `-d`, `--json`, `--data-binary` and `-H`.

First record each request with `Record-CurlExchange.ps1`, then assert against `surl`. Never use the Curl port (ADR-0003). Follow the existing `UpstreamCurl...SurlOver...Tests` classes in `Conformance/Surl.Conformance.UnitTests` for how the pinned curl is located and how a missing build marks a test Inconclusive.

The three cases:
1. `curl -s -w "%{http_code}" --json '{"query":"{a}"}' http://127.0.0.1:<port>/graphql`, against `--allow-anonymous --seed routes:add_route;method=POST;path=/graphql;status=200;content_type=application/json;body=...`;
2. `curl -s --data-binary @call.bin -H "Content-Type: application/connect+proto" -o out.bin ...`, against a `body_base64` route; `out.bin` must equal the seeded bytes;
3. `curl -s --json @span.json http://.../v1/traces`, against a `200` route, with curl exiting 0.

## Acceptance criteria

- [x] `UpstreamCurlPostsToSurlScriptedRoutesTests` holds the three cases, each `[TestCategory("Integration")]`, and each passes on Windows with the pinned build present.
- [x] Each case checks curl's exit code (0), the status, and the body byte for byte against the seed.
- [x] Each case reads the request back with `read_requests` and checks that the body curl sent is the one recorded with `Record-CurlExchange.ps1`. The recorded fixture bytes are committed beside the test, as the other upstream test classes do.
- [x] `dotnet build -warnaserror` is clean, and the fast tests (`TestCategory!=Integration`) pass.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: BL-2609 decided: the binary case seeds `body_base64` (Text argument) in a `--seed` item, at most about 3 KiB of bytes; give a content type, or `application/octet-stream` is the default.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. Three Integration tests pin pinned curl 8.21.0's POSTs to scripted routes (exit 0, status, body, request read back)
