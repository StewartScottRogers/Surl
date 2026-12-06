---
id: BL-2430
title: Make the WebTransport datagram-requirement and CONNECT-authentication rows say what their tests assert
priority: Normal
assignee: Claude
pipeline: direct
depends-on: [BL-2429]
touches: [Protocols/Http/Surl.Extended.Protocol.WebTransport.UnitTests, Documentation/Conformance/Extended/WebTransport.md]
requirement: none
created: 2026-12-05
completed: 2026-12-06
---
# BL-2430 — Make the WebTransport datagram-requirement and CONNECT-authentication rows say what their tests assert

## Goal

WTH3-3.1-6 and Surl-7-2 claim only what their tests assert.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure (judged by draft-ietf-webtrans-http3).

1. **WTH3-3.1-6** adds "a non-zero `max_datagram_frame_size`" to the `WT_REQUIREMENTS_NOT_MET` close, but `WebTransportConnectHandler.cs:97` checks only the two settings and `Http3ExtendedConnectSession.cs:152` treats the datagram parameter differently. Add a test of what a client with `max_datagram_frame_size` 0 or absent actually gets; if it is not `WT_REQUIREMENTS_NOT_MET`, re-word the row to the two settings and file a task recording the spec gap.
2. **Surl-7-2 (contradicts a test)** says a bad credential is refused `401`; `RefuseAsync_ConnectWithAWrongLogin_IsAnswered403` asserts `403`, no Bearer test exists, and no delay is asserted. Re-word to "a bad one gets the policy's verdict (`401` challenge or `403`, per Surl-7-3), never served as anonymous", cite `RefuseAsync_ConnectWithAWrongLogin_IsAnswered403` and `RefuseAsync_NegotiateCredentialsUnderAllowAnonymous_AreAnswered401NotServedAsAnonymous`, attribute any delay to the policy (Surl.Authentication), and add a Bearer case if the test fakes allow it.

## Acceptance criteria

- [x] WTH3-3.1-6 says what a passing test shows for `max_datagram_frame_size`, and any spec gap is filed as a task.
- [x] Surl-7-2 no longer says `401` for every bad credential and cites the tests above.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-06: Doing -> Done. WTH3-3.1-6 and Surl-7-2 say what their tests assert; datagram-size gap filed as BL-2438
