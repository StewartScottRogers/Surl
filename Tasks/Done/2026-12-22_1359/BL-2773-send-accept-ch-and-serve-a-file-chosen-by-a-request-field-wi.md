---
id: BL-2773
title: Send Accept-CH and serve a file chosen by a request field with Vary
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2772, BL-2617, BL-2878]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2773 — Send Accept-CH and serve a file chosen by a request field with Vary

## Goal

Given ADR-0226's rules (decisions 3 to 8 and 10), the HTTP server does the following:
- adds `Accept-CH` and `Critical-CH` to its answers, one merged line each, for the paths their patterns match (`ClientHintHeaderRules`, `ClientHintHandler`, beside `CookieHandler`, HTTP/1.x, HTTP/2 and HTTP/3);
- for a path with `--vary` rules (`ClientHintVariantRules`), serves the content-store file of the first rule, in the order given, whose field matches by the `*` glob, else the path's own file; a chosen file that is missing answers `404`;
- adds `Vary` on `200`, `206` and `304` answers to `GET` and `HEAD`, naming every field of every rule whose pattern matches the path (and each critical hint), merged into an existing `Vary`, `Vary: *` left alone, whether a rule matched or not;
- publishes one `ClientHintRuleAppliedEvent` (BL-2878) per `GET` or `HEAD` to a path a `--vary` pattern matches.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 22. ADR-0226 (BL-2772) is the design. BL-2617 adds response fields on the same answer path; build on it rather than beside it. The rules arrive as constructor data; BL-2774 adds the options.

Oracle: RFC 8942 sections 2.2, 3.1, 3.2 and 4.2, the `Critical-CH` draft (`draft-davidben-http-client-hint-reliability-02`, section 3; not in RFC 8942) and RFC 9110 section 12.5.5. BL-2777 pins pinned upstream curl 8.21.0's requests.

## Acceptance criteria

- [x] With `Accept-CH` configured, every answer from the configured scope carries it byte for byte (a test).
- [x] A request with `Sec-CH-UA-Mobile: ?1` to a ruled path gets that rule's file, and one with `?0` or no field gets the path's own file (ADR-0226 decision 7). Each carries `Vary: Sec-CH-UA-Mobile` (tests).
- [x] Conditional requests and ranges still work on the chosen file, and its `ETag` differs from the fallback's (a test).
- [x] The rule that chose the file (`RuleNumber`, `Field`, `Value`, `File`), or `0` when none did, is published as a `ClientHintRuleAppliedEvent` (a test), and a test shows a rule applying after the login and not to a route-answered request.
- [x] A rule whose file is missing answers `404`, several rules combine first match wins, and a `Vary` already present is merged into (tests).
- [x] Without rules, answers are unchanged (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

Built in Surl.Protocol.Http.UnitLibrary: ClientHintHeaderRule(s), ClientHintVariantRule(s), ClientHintChoice, ClientHintHandler (outside ResponseHeaderHandler, all HTTP versions), and HttpRequestAnswerer.PathToServe. Vary is added when a matching --vary rule names a field or a matching --critical-ch names a hint (the draft's SHOULD), so a critical-only path also varies. Coverage of the library measured 100% line, 100% branch, worst CRAP 10.

## Log

- 2026-12-11: Created.
- 2026-12-12: Amended by BL-2772 (ADR-0226): Critical-CH, the event, first-match and merge rules named; depends on BL-2878.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. The HTTP server sends merged Accept-CH and Critical-CH, serves the file a --vary rule chooses by a request field, adds Vary, and publishes ClientHintRuleAppliedEvent (ADR-0226)
