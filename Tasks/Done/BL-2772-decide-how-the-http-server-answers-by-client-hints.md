---
id: BL-2772
title: Decide how the HTTP server answers by client hints
priority: Low
assignee: Claude
pipeline: docs
depends-on: [BL-2616]
touches: [Documentation/Planning/Decisions/ADR-0226-the-http-server-answers-by-client-hints.md, Documentation/Planning/Decisions/README.md, Documentation/Product/Requirements.md]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2772 — Decide how the HTTP server answers by client hints

## Goal

ADR-0226 decides the HTTP server's client-hint behaviour, with an opt-in:
- it sends `Accept-CH` naming the hints wanted;
- it serves a different file per value of a named request field (the report suggests `--vary <path>=Sec-CH-UA-Mobile:?1=<file>`), with `Vary` naming that field.

A test then sees the version a browser would get.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22. Waiting on it: `client-hints-send-user-agent-client-hints` and its agent twin. Today the hints arrive, and the same file is served whatever they say.

ADR-0209 (BL-2616) decides `--add-header`. `Accept-CH` alone could be an added field, so this ADR decides whether `--accept-ch` is its own option or is `--add-header` plus `--vary`, and depends on that ADR for the reason. The `--vary` choice is new: a selection rule, not a field.

Oracle: upstream curl and the specifications. RFC 8942 (HTTP Client Hints: `Accept-CH`, `Vary`, `Critical-CH`) and RFC 9110 section 12.5.5 (`Vary`) judge the answer. Pinned upstream curl 8.21.0 (reference build in `UpstreamCurlBuilds.json`, SHA-256 0E773709...8778, `--help all` read 2026-12-11) sends hints with `-H`, and BL-2777 pins that.

## Acceptance criteria

- [x] `ADR-0226-the-http-server-answers-by-client-hints.md` is "Decided by Claude under Stewart's delegation", listed in the README, and decides:
  - the options' names and grammar;
  - how several rules on one path combine (first match, or a fallback file);
  - the answer when no rule matches (the path's own file);
  - `Critical-CH` in or out;
  - that `Vary` names every field a rule reads.
- [x] Stand-in: what the event stream shows (which rule chose the file), and that rules are configuration, not a store, unless the ADR decides otherwise with the reason.
- [x] The ADR names the `SurlServerOptions` members, `start_server`'s reach and the `http` `--aihelp` topic. `Documentation/Product/Requirements.md` gains the row.

## Notes

ADR-0226 decided 2026-12-12: `--accept-ch`, `--critical-ch`, `--vary` (first match, the path's own file as fallback, `Vary` on every field read, `Critical-CH` in, from the expired draft since RFC 8942 has no such field), a `ClientHintRuleAppliedEvent`, rules as configuration not a store. Filed BL-2878; amended BL-2773 to BL-2777. FR-102 added.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. ADR-0226 decides client-hint answers (--accept-ch, --critical-ch, --vary); BL-2878 filed, BL-2773 to BL-2777 amended
