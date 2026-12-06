---
id: BL-2414
title: Make the Grpc matrix rows say what their tests assert and add the deadline and reflection tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Grpc.UnitTests, Documentation/Conformance/Extended/Grpc.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2414 — Make the Grpc matrix rows say what their tests assert and add the deadline and reflection tests

## Goal

Every `Documentation/Conformance/Extended/Grpc.md` row below is proved by the tests its "Covered by" cell names, or says only what they prove.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. A Curl-port live test is never proof (ADR-0083). Where a row says "after the refusal delay", re-word it as the authentication policy's delay (Surl.Authentication) rather than test it here. Check each finding first; if one is wrong, say so in the Log and skip it. Do not add tests to `Conformance` or `Foundation` projects in this task.

1. **HTTP2-Timeout-4**: only the Trailers-Only deadline is asserted (`GrpcStreamHandlerTests.cs:351-361`). Add `ServeStreamAsync_DeadlinePassingAfterAReply_EndsDeadlineExceededInTheTrailers` (Chat call, `grpc-timeout: 1m`, a first request that replies, a second that would delay; assert the reply, then `grpc-status: 4` in trailers).
2. **Reflection-5**: no method or message symbol is tested. Add `ServerReflectionServiceTests.Answer_FileContainingSymbolForAMethodAndForAMessage_ReturnsTheDeclaringFile` for `surl.test.Echo.Chat` and `surl.test.EchoRequest`.
3. **Reflection-4**: no served file has dependencies; add to the row that only the single-file case is observable (as Reflection-8 says).
4. **Surl-Auth-3**: the cited `Call_WithoutCredentials_IsUnauthenticated` runs without `--allow-anonymous`, the opposite of the row's anonymous half. Re-word the row to what its cited tests assert, and cite the `--allow-anonymous` tests that show anonymous calls served (e.g. `Echo_OverTls_RepliesWithTheMessage`) only as live evidence, not proof.
5. **HTTP2-Security-2**: nothing asserts TLS 1.2/1.3 only or a no-ALPN client served. Trim the row to what is asserted (ALPN `h2` offer via `TlsApplicationProtocolsTests`), or cite tests that prove the rest if they exist.
6. **Surl-Auth-1**: the Bearer-to-empty-name mapping is in Surl.Authentication; cite its test there or word the row "Bearer is passed to the session".

## Acceptance criteria

- [x] The tests of items 1 and 2 exist, pass, and are cited in HTTP2-Timeout-4 and Reflection-5.
- [x] Reflection-4, Surl-Auth-3, HTTP2-Security-2 and Surl-Auth-1 claim nothing their cited tests do not assert.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. Deadline-after-reply and reflection method/message tests added; Grpc matrix rows trimmed to what tests assert. 32438 fast tests passed.
