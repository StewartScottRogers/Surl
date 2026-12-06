---
id: BL-2434
title: Make the Amqp1 security and type rows say what their tests assert and add the header-after-outcome and unknown-descriptor tests
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests, Documentation/Conformance/Extended/Amqp1.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2434 — Make the Amqp1 security and type rows say what their tests assert and add the header-after-outcome and unknown-descriptor tests

## Goal

Five `Amqp1.md` security and type rows are proved by the tests they cite.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure. A Curl-port live test is never proof (ADR-0083). BL-2435 and BL-2436 edit other rows of the same matrix after this one.

1. **Security-5.3.3.5-3 (stale)** says a SASL frame after the outcome closes "with no bytes"; `Amqp1SecurityNegotiationTests.cs:190-191` and `Amqp1SecurityNegotiation.cs:16-18` answer `AMQP 0 1 0 0`, then close. Re-word to that.
2. **Security-5.3.1-2**: no test sends a different 8-byte header after the outcome. Add `NegotiateAsync_OtherHeaderAfterTheOutcome_IsAnsweredWithTheAmqpHeaderAndClosed` (data rows for the SASL and TLS headers).
3. **Security-5.3.3.5-2** "after the policy's delay": re-word to attribute it to Surl.Authentication.
4. **Surl-Sasl-1**: cite `NegotiateAsync_AnonymousWhenAllowed_IsOfferedLastAndAcceptedWithNoAccount` (`:100-111`) and drop the live `Login_WithAWrongPassword_IsRefused` citation as proof.
5. **Types-1.2-2**: add `Amqp1BusMessagesTests.ToBusMessage_UnknownDescribedValueInAnnotationsAndProperties_IsReadAndKept`.

## Acceptance criteria

- [x] Security-5.3.3.5-3, Security-5.3.3.5-2 and Surl-Sasl-1 claim only what their cited tests assert.
- [x] The tests of items 2 and 5 exist, pass and are cited.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Amqp1 security and type rows say what their tests assert; header-after-outcome and unknown-descriptor tests added
