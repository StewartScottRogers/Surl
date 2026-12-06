---
id: BL-2415
title: Correct the stale Coap proxy and requests-in-progress rows and add the three missing Coap tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Coap.UnitTests, Documentation/Conformance/Extended/Coap.md, Documentation/Planning/Decisions/ADR-0097-how-the-coap-server-answers-coap-and-coaps.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2415 — Correct the stale Coap proxy and requests-in-progress rows and add the three missing Coap tests

## Goal

The Coap matrix and ADR-0097 describe the proxy and requests-in-progress behaviour the code has, and three overclaiming rows are proved by tests.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. Check each finding first; if one is wrong, say so in the Log and skip it.

1. **RFC7252-5.7.2-1 (stale)** says the server "never serves a Proxy-Uri request as local, whatever its authority (ADR-0097, amendment 1)". Since BL-750 (`d57dcf318`), a Proxy-Uri or Proxy-Scheme naming this listener is served as local: `CoapProtocolServerTests.cs:278-287` (`ServeAsync_ProxyUriNamingTheListener_IsServedAsALocalRequest`) and `:302` (`ServeAsync_ProxySchemeCoapWithoutAUriHost_IsServedAsALocalRequest`); naming another listener is `5.05` (`:289-300`). Re-word the row and cite those tests. Add an amendment to ADR-0097 recording that amendment 1's "never served as local" was superseded by BL-750 (do not rewrite amendment 1).
2. **RFC7252-4.7-1 (stale)** says the 8-requests-in-progress bound "is not a separate limit". ADR-0097 amendment 2 and `CoapRefusals.RequestsInProgressPerFlow = 8` say it is. Re-word per amendment 2 and cite `CoapFlowSessionTests.ServeAsync_NinthRequestInProgress_IsAnAckWith503AndMaxAge5`, `ServeAsync_NonInPlaceOfTheNinthRequestInProgress_IsIgnored` and `ServeAsync_ADuplicateWhileEightRequestsAreInProgress_IsStillAnsweredFromTheCache`.
3. **RFC7959-7-1**: no test sends a Block1 continuation block from a peer without write rights. Add `CoapResourceAnswererTests.AnswerAsync_Block1ContinuationBlock_IsRefusedWhereTheFirstBlockWouldBe`.
4. **RFC6690-4.1-1** "percent-decoded and compared bitwise": add data rows to the resource-directory filter test (`href=/a%62.txt` matches `/ab.txt`; `href=/A*` matches nothing).
5. **RFC7641-4.4-1** 24-bit Observe numbers: add a test where the counter passes 0xFFFFFF and assert the low 24 bits, or trim the row to "strictly increasing" if the counter cannot be seeded without production change.

## Acceptance criteria

- [x] RFC7252-5.7.2-1 and RFC7252-4.7-1 say what the cited tests assert and cite them.
- [x] ADR-0097 has an amendment noting BL-750 superseded amendment 1's proxy statement.
- [x] The tests of items 3 and 4 exist, pass and are cited; item 5 has a test or a trimmed row.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Coap proxy and in-progress rows corrected, ADR-0097 amendment 4, Block1 refusal, href A* and 24-bit Observe wrap tests added; percent-decoding filed as BL-2437
