---
id: BL-2616
title: Decide how surl adds response header fields per path (--add-header)
priority: High
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0209-surl-adds-response-header-fields-per-path.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2616 — Decide how surl adds response header fields per path (--add-header)

## Goal

ADR-0209 decides the option that adds header fields of a test's choosing to HTTP answers, by path pattern or `*`. It covers the grammar, where the fields apply, what is refused, and how all three hosts reach it.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 3. Seven recipes wait on it: Structured Fields (console, C# and agent), RateLimit (console and agent) and Content-Digest (console and agent).

The report asks for `--add-header <path or *>=<field>: <value>`, repeatable. Today `surl` has `--set-cookie` (ADR-0189, the model to follow) and the `routes` store's `headers` (ADR-0201). Route headers only reach scripted answers; served files cannot get a field, so `Content-Digest` on a served file is impossible today.

Oracle: upstream curl. The pinned upstream curl 8.21.0 reference build (`UpstreamCurlBuilds.json`, SHA-256 0E773709...8778) reads response fields with `-i` and `-D`. BL-2621 measures them.

Decide by the standing rules (root `CLAUDE.md`, "Decisions"). Configuration as data: one model for the command line, the `-K` file, `Surl.Api`, `surl-mcp` and the control endpoint, which only grows.

## Acceptance criteria

- [x] `ADR-0209-surl-adds-response-header-fields-per-path.md` exists, is marked "Decided by Claude under Stewart's delegation", and is listed in the ADR README. It decides:
  - the option's name and grammar, including the pattern's matching rule (match ADR-0201 decision 3's `*`);
  - repeat and order;
  - which answers get the fields: files, routes, `304`, `4xx` and `5xx` refusals, `HEAD`;
  - HTTP/1.1, HTTP/2 and HTTP/3;
  - the fields refused as reserved (framing and connection fields at least), and the exit code and text of each refusal;
  - precedence against a route's own `headers` and against `--set-cookie`.
- [x] The ADR names the hosts' surfaces: `SurlServerOptions.ResponseHeaders` (an `IList<string>`, one option value per item), and `start_server` through `arguments`, or a field if the ADR finds one is needed. It also names the `--aihelp` topic and category the option sits in.
- [x] The ADR states how the RateLimit recipe's quota (a `429` past N requests) is served: by routes with `times` (ADR-0201), or by something new. If something new is needed, the ADR names it as follow-up work.
- [x] The ADR states how a test observes the fields: the exchange recording already holds the answer bytes; say whether anything more is published.
- [x] `Documentation/Product/Requirements.md` gains a functional requirement row for the option, citing ADR-0209.

## Notes

## Log

- 2026-12-11: Created.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Doing -> Done. ADR-0209 decided: --add-header, decorator beside CookieHandler, RateLimit quota via routes
