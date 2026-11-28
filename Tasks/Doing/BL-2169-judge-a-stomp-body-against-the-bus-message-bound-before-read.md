---
id: BL-2169
title: Judge a STOMP body against the bus message bound before reading it under any --max-message
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: NFR-014
created: 2026-11-28
completed:
---
# BL-2169 — Judge a STOMP body against the bus message bound before reading it under any --max-message

## Goal

The `stomp` and `stomps` broker refuses a body past the smaller of `--max-message` and the bus's `MaxMessageBytes` from `content-length` before the body is read, or as it is read without one, as ADR-0118 decision 8 says, and the ERROR still carries `receipt-id` when the frame carried `receipt` (decision 6).

## Context

Noticed while working BL-2151. `StompServerConnection.MaxBodyBytes` gives `StompFrameReader` the bus's bound only under `--max-message 0`. With a `--max-message` above the bus's bound (`--max-filesize`), the reader takes the whole body and the bus then refuses the SEND (at COMMIT for a transaction's held SEND). The reader's own body refusal carries no `receipt-id`, although the headers are already read, so giving it the smaller bound also needs the receipt passed to the violation. The bus's `MessageTooLarge` arm in `StompServerConnection.Routing.cs` (`RefusalMessage`) then has no SEND that reaches it, so it goes, or stays covered another way. Stand-in: a test with a small bus bound sees the refusal without sending the whole body; nothing new to seed, reset or publish on the event stream.

## Acceptance criteria

- [ ] A server test with the default `--max-message` and a bus `MaxMessageBytes` of 4 answers `ERROR` `Frame too large` to a SEND with `content-length:5` whose body never arrives.
- [ ] A server test shows the same for a body without `content-length`, refused before its NUL arrives.
- [ ] A server test shows that `ERROR` carries `receipt-id` when the SEND carried `receipt`.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the STOMP library keeps 100% line and branch coverage.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
