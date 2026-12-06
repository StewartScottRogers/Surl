---
id: BL-2429
title: Add the WebTransport tests for reset reliable size, echo cap, close-session silence and CONNECT ordering
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Documentation/Conformance/Extended/WebTransport.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2429 — Add the WebTransport tests for reset reliable size, echo cap, close-session silence and CONNECT ordering

## Goal

Four `WebTransport.md` rows are proved by tests.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code (extending the test client or fakes is fine); if a new test fails, leave it out, change neither code nor row, and file a task naming the failure (judged by draft-ietf-webtrans-http3). BL-2430 edits other rows of the same matrix after this one.

1. **WTH3-4.4-1** `RESET_STREAM_AT` with a Reliable Size at least the header written: no test asserts the reliable size (production `WebTransportSession.cs:603`, `:637`). Expose it in the test client and add `ServeAsync_ClientClosesTheSession_ResetsEachStreamAtOrAboveTheHeaderLength`.
2. **Surl-8-3** stream echo capped at 65536 bytes (reading pauses): add a test that sends 65537 bytes while the server's write is blocked and asserts no more than 65536 were read.
3. **WTH3-6-4** after `WT_CLOSE_SESSION` the server opens no stream and sends no datagram: extend a cited test to assert nothing more is written after the close.
4. **WTH3-3.2-6** no capsule processed before the `200`: add a test that sends a capsule with the CONNECT and asserts the `200` comes before any capsule answer.

## Acceptance criteria

- [x] The tests of items 1 to 4 exist, pass and are cited in their rows.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Four WebTransport.md rows now cite tests: Reliable Size, echo cap, close-session silence, 200 before capsule; 32402 fast tests pass
