---
id: BL-2428
title: Make the McpServer matrix rows say what their tests assert and pin invalid_grant in the token tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.McpServer.UnitTests, Documentation/Conformance/Extended/McpServer.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2428 — Make the McpServer matrix rows say what their tests assert and pin invalid_grant in the token tests

## Goal

Three `McpServer.md` rows claim only what their tests assert.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. A Curl-port live test is never proof (ADR-0083).

1. **Surl-Stdio-4 (contradicts its tests)** says an over-`--max-message` message is `-32600` "with a null `id`"; `McpStreamSessionTests.cs:112-118` asserts `"id":1` and `McpStdioCompositionTests.cs:154-156` asserts `"id":2`. Re-word to "carrying the request's own `id`".
2. **Surl-Http-4**: the cited tests prove only port 443 and `CertificateProblem`. Trim the row to that and cite shared tests for ALPN and TLS versions if they cover `mcps`; otherwise say they are not asserted for `mcps`.
3. **OAuth-8**: `McpTokenEndpointTests.ServeAsync_RefreshTokenOlderThanADay_IsInvalidGrant` (`:171-180`) asserts only `400`. Assert the `{"error":"invalid_grant"}` body there, and in `ServeAsync_CodeOlderThanTenMinutes_IsInvalidGrant` and `ServeAsync_CodeUsedTwice_IsInvalidGrantTheSecondTime`.

## Acceptance criteria

- [x] Surl-Stdio-4 says the answer carries the request's own `id`.
- [x] Surl-Http-4 claims only what its cited tests assert.
- [x] The three token tests assert the `invalid_grant` body and pass.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. McpServer rows Stdio-4 and Http-4 say what their tests assert; token tests pin the invalid_grant body
