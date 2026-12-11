---
id: BL-2773
title: Send Accept-CH and serve a file chosen by a request field with Vary
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2772, BL-2617]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed:
---
# BL-2773 — Send Accept-CH and serve a file chosen by a request field with Vary

## Goal

Given ADR-0226's rules, the HTTP server does the following:
- adds `Accept-CH` (and `Critical-CH` if decided) to its answers;
- for a path with field rules, serves the file whose rule matches the request's field value;
- adds `Vary` naming each field read, whether a rule matched or not.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22. ADR-0226 (BL-2772) is the design. BL-2617 adds response fields on the same answer path; build on it rather than beside it. The rules arrive as constructor data; BL-2774 adds the options.

Oracle: RFC 8942 sections 3 and 4 and RFC 9110 section 12.5.5. BL-2777 pins pinned upstream curl 8.21.0's requests.

## Acceptance criteria

- [ ] With `Accept-CH` configured, every answer from the configured scope carries it byte for byte (a test).
- [ ] A request with `Sec-CH-UA-Mobile: ?1` to a ruled path gets that rule's file, and one with `?0` or no field gets the fallback ADR-0226 decides. Each carries `Vary: Sec-CH-UA-Mobile` (tests).
- [ ] Conditional requests and ranges still work on the chosen file, and its `ETag` differs from the fallback's (a test).
- [ ] The rule that chose the file is published on the event stream (a test).
- [ ] Without rules, answers are unchanged (a test).
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

## Log

- 2026-12-11: Created.
