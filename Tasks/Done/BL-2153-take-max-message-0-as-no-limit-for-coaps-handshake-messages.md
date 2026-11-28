---
id: BL-2153
title: Take --max-message 0 as no limit for coaps handshake messages
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary, Protocols/Http/Surl.Extended.Protocol.Coap.UnitTests]
requirement: NFR-015
created: 2026-11-28
completed: 2026-11-28
---
# BL-2153 — Take --max-message 0 as no limit for coaps handshake messages

## Goal

With `--max-message 0` a `coaps` DTLS handshake completes: `--max-message` bounds no handshake message (ADR-0006 section 1). This task changes nothing in `Documentation/Product/Requirements.md`; BL-2157 re-states NFR-014 to NFR-016.

## Context

Found while working BL-2120 (2026-11-28). `Protocols/Http/Surl.Extended.Protocol.Coap.UnitLibrary/SecureCoapProtocolServer.cs` (`OptionsFor`) passes `(int)Math.Min(context.Limits.MaxMessageBytes, int.MaxValue)` as `DtlsServerOptions.MaximumMessageLength`. `Surl.Dtls`' `DtlsHandshakeReassembler` takes it as the most body bytes it may hold, so 0 makes every fragment of a non-empty message `OverLimit` (ADR-0087 decision 9's `handshake_failure`). Pass `int.MaxValue` for 0 here; `Surl.Dtls` needs no change, and each message stays bounded by its 24-bit length field. `CoapFlowSession` already treats 0 as no limit, and `CoapRefusals` leaves out `Block1` when no message limit refuses; check the project's other uses of the limit and guard any with the same fault. Stand-in: a test that turns the limit off can handshake with a long client certificate chain; nothing new to seed, reset or publish on the event stream.

## Acceptance criteria

- [x] A test in `SecureCoapProtocolServerTests` completes a DTLS handshake with `MaxMessageBytes` 0 and gets an answer to a CoAP request over it.
- [x] A test covers a `MaxMessageBytes` above `int.MaxValue` completing the handshake too.
- [x] The existing test or a new one still shows a small non-zero `MaxMessageBytes` failing the handshake as ADR-0087 decision 9 says.
- [x] `dotnet build Protocols/Http/Surl.Extended.Protocol.Coap.UnitTests -warnaserror` is clean and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- `SecureCoapProtocolServer.MaximumHandshakeMessageLength` passes `int.MaxValue` for a `MaxMessageBytes` of 0; `Surl.Dtls` is unchanged. No ADR: ADR-0006 section 1 already decides it.
- Tests: `ServeAsync_MaxMessageZeroOrPastIntMaxValue_CompletesTheHandshakeAndAnswersTheGet` (rows 0 and `int.MaxValue + 1`; row 0 failed before the fix) and the new `ServeAsync_HandshakeMessagePastMaxMessage_IsRefusedWithHandshakeFailure` (limit 6, under the 7-byte PSK `ClientKeyExchange`).
- The library's other uses of the limit (`CoapFlowSession`, `CoapRefusals`) already treat 0 correctly; no other change.
- Verified 2026-11-28: `dotnet build -warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests 30720 passed, 0 failed, 3 skipped. Integration tests not run: no network or file-system code changed.
- Filed BL-2170: `Surl.Dtls` buffers fragments for any later `message_seq`, contrary to ADR-0087 decision 9, which matters most with the limit off.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A coaps DTLS handshake completes with --max-message 0; a small limit still refuses it with handshake_failure.
