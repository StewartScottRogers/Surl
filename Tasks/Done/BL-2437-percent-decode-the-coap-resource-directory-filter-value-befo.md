---
id: BL-2437
title: Percent-decode the Coap resource directory filter value before comparing it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2415]
touches: [Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Coap.UnitTests, Documentation/Conformance/Extended/Coap.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2437 — Percent-decode the Coap resource directory filter value before comparing it

## Goal

A `/.well-known/core` query such as `href=/a%62.txt` matches the link `</ab.txt>`, as row Coap:RFC6690-4.1-1 ("percent-decoded and compared bitwise") says.

## Context

Found by BL-2415 (matrix-assertion audit item 4). Its test row `[DataRow("href=/a%62.txt", "</ab.txt>;ct=0;sz=2;obs")]` in `CoapResourceDirectoryTests.Write_FirstQueryWithAValue_FiltersTheLinks` FAILED: the answer was empty, so `CoapResourceDirectory`'s `Matches` (in `Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary/CoapResourceDirectory.cs`) compares the filter value without percent-decoding it. BL-2415 left that row out and changed neither code nor the matrix row. Either decode the value (RFC 6690 section 4.1, RFC 3986) and add the row back, or, if Uri-Query values arrive already decoded, re-word the matrix row and ADR-0097 to say so.

## Acceptance criteria

- [x] `href=/a%62.txt` matches `/ab.txt` in the filter test, or the row and ADR say why it need not.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Uri-Query arrives unescaped (RFC 7252 6.4/6.5), so the filter is compared as sent; row Coap:RFC6690-4.1-1 and ADR-0097 amendment 5 say so, tests added
