---
id: BL-2169
title: Judge a STOMP body against the bus message bound before reading it under any --max-message
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Documentation/Conformance/Extended/Stomp.md]
requirement: NFR-014
created: 2026-11-28
completed: 2026-11-28
---
# BL-2169 — Judge a STOMP body against the bus message bound before reading it under any --max-message

## Goal

The `stomp` and `stomps` broker refuses a body past the smaller of `--max-message` and the bus's `MaxMessageBytes` from `content-length` before the body is read, or as it is read without one, as ADR-0118 decision 8 says, and the ERROR still carries `receipt-id` when the frame carried `receipt` (decision 6).

## Context

Noticed while working BL-2151. `StompServerConnection.MaxBodyBytes` gives `StompFrameReader` the bus's bound only under `--max-message 0`. With a `--max-message` above the bus's bound (`--max-filesize`), the reader takes the whole body and the bus then refuses the SEND (at COMMIT for a transaction's held SEND). The reader's own body refusal carries no `receipt-id`, although the headers are already read, so giving it the smaller bound also needs the receipt passed to the violation. The bus's `MessageTooLarge` arm in `StompServerConnection.Routing.cs` (`RefusalMessage`) then has no SEND that reaches it, so it goes, or stays covered another way. Stand-in: a test with a small bus bound sees the refusal without sending the whole body; nothing new to seed, reset or publish on the event stream.

## Acceptance criteria

- [x] A server test with the default `--max-message` and a bus `MaxMessageBytes` of 4 answers `ERROR` `Frame too large` to a SEND with `content-length:5` whose body never arrives.
- [x] A server test shows the same for a body without `content-length`, refused before its NUL arrives.
- [x] A server test shows that `ERROR` carries `receipt-id` when the SEND carried `receipt`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the STOMP library keeps 100% line and branch coverage.

## Notes

- `StompServerConnection.MaxBodyBytes` is the smaller of `--max-message` (0 is off) and the bus's
  `MaxMessageBytes`. The bus's `MessageTooLarge` arm in `RefusalMessage` is removed: a SEND's bus
  message holds its body alone, no native form, so the reader's bound refuses every SEND the bus
  would, a transaction's held one included (now at the SEND, no longer at COMMIT).
- The reader puts the frame's `receipt` on the refusal whatever the command, CONNECT included, as
  `RequireNoBody` already does for a body on CONNECT.
- ADR-0118 decision 8 already says this, so no new ADR.
- Added `Documentation/Conformance/Extended/Stomp.md` to `touches` (STOMP12-Size-3 names the new
  tests); no task in Doing names it.
- Tests: `ServeAsync_ABodyPastTheBusBound_IsFrameTooLargeBeforeTheFrameEnds` and
  `ServeAsync_ABodyPastTheBusBoundOnAFrameWithAReceipt_IsFrameTooLargeWithItsReceiptId` (4 cases
  failed before the fix). STOMP tests 220 passed; every fast test project passed;
  `Measure-CodeQuality.ps1` reports 0 failing members for the STOMP library.
- Filed BL-2173: the `Malformed frame` ERRORs for a bad `content-length` or a missing body NUL
  still carry no `receipt-id`.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. stomp and stomps refuse a body past the smaller of --max-message and the bus's message bound before reading it, with receipt-id when the frame carried receipt
