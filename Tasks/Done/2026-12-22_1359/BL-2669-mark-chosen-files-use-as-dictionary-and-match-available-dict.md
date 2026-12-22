---
id: BL-2669
title: Mark chosen files Use-As-Dictionary and match Available-Dictionary requests
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2668]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-11
---
# BL-2669 — Mark chosen files Use-As-Dictionary and match Available-Dictionary requests

## Goal

Given dictionary rules, the HTTP server adds `Use-As-Dictionary` to each dictionary file's answer. For a request it can compress, it finds the dictionary whose SHA-256 the `Available-Dictionary` field names and whose `match` pattern fits the request URL.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 4. ADR-0214 (BL-2668) is the design.

The match result is handed to BL-2670's encoder. Until that lands, a match changes no body.

Oracle: specification (ADR-0210), RFC 9842:
- section 2.1: `Use-As-Dictionary` as a Structured Fields dictionary with `match`, `match-dest`, `id` and `type`;
- section 2.2: `Available-Dictionary` as an sf-binary SHA-256;
- section 2.2.2: `Dictionary-ID`;
- the URL Pattern matching section.

Test values are written from the RFC's examples.

## Acceptance criteria

- [x] A dictionary file's answer carries `Use-As-Dictionary` exactly as configured, serialized as RFC 8941 requires (a test).
- [x] A request whose `Available-Dictionary` holds the dictionary's SHA-256 and whose path fits `match` finds that dictionary. A wrong hash or a path outside `match` finds none (tests).
- [x] `match` supports literals, `*` and `:name` only, refusing every other pattern syntax with a reason, and defaults to `/*`; `match-dest` is checked against `Sec-Fetch-Dest` only when that field is present; `Dictionary-ID` is read, not checked (tests).
- [x] A request with `Sec-Fetch-Mode: cors` and an `Origin` gets a dictionary answer only when the response's `Access-Control-Allow-Origin` is `*` or the `Origin` (ADR-0214 decision 6; a test).
- [x] A hash mismatch, a non-matching path or a missing dictionary file serves identity and the reason is available for the `Missed` event (tests).
- [x] A malformed `Available-Dictionary` is ignored, never refused, as the RFC says (a test).
- [x] Without dictionary rules, every answer is as before (a test).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the library stays at 100% line and branch coverage.

## Notes

- RFC 9842 was read in full from the downloaded rfc-editor text; ADR-0214 Amendment 1 lists what it settled and corrects decision 6 (the section 9.3.3 algorithm also reads `Sec-Fetch-Site`, so a cors test sends `Sec-Fetch-Site: cross-site`), notes that `Vary` on identity answers and the 8 MiB window are Surl's own bounds, and that "ignored when malformed" is Surl's rule (RFC 9842 section 9.1 implies it).
- `CompressionDictionaryRules.FindAsync` returns the rule, the dictionary bytes, the hash, the miss reason and the `Dictionary-ID` read; BL-2670 uses it. `Vary` is BL-2670's. The option and the rules store are BL-2671 and BL-2834.
- Measured: `Measure-CodeQuality.ps1 -Library Surl.Protocol.Http.UnitLibrary` 100% line, 100% branch, 0 failing members, worst CRAP 10.

## Log

- 2026-12-11: Created.
- 2026-12-11: Amended by ADR-0214 (BL-2668): see the criteria and Context; the ADR is the design.
- 2026-12-11: Backlog -> Doing.
- 2026-12-11: Marking (CompressionDictionaryHandler), matching (CompressionDictionaryRules.FindAsync, CompressionDictionaryMatchPattern, CompressionDictionaryRule) and ADR-0214 Amendment 1 built; coverage measured.
- 2026-12-11: Doing -> Done. The HTTP server marks dictionary files with Use-As-Dictionary and finds the dictionary an Available-Dictionary request names (hash, match, match-dest, CORS rule, miss reasons); ADR-0214 amended from the full RFC 9842 text.
