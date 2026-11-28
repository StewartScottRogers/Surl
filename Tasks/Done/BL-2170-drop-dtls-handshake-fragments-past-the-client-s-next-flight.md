---
id: BL-2170
title: Drop DTLS handshake fragments past the client's next flight instead of buffering them
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Cryptography/Surl.Dtls.UnitLibrary, Cryptography/Surl.Dtls.UnitTests, Documentation/Planning/Decisions/ADR-0087-how-surls-dtls-1-2-server-handshakes-for-coaps.md, Protocols/Http/Surl.Extended.Protocol.Coap.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2170 — Drop DTLS handshake fragments past the client's next flight instead of buffering them

## Goal

A DTLS handshake fragment whose `message_seq` is past the client's next flight is dropped and reserves no memory, as ADR-0087 decision 9 says.

## Context

Found while working BL-2153 (2026-11-28). ADR-0087 decision 9's `--max-message` row says "Fragments of a later flight than the next one are dropped, not buffered", but `Cryptography/Surl.Dtls.UnitLibrary/DtlsHandshakeReassembler.cs` (`Accept`) buffers any `message_seq` at or past `NextMessageSeq`, and `DtlsServerSession.AcceptHandshakeFragments` filters none. `StartPartial` allocates the whole claimed length (a byte array and a bool array) from one small fragment, so with `--max-message 0` (`int.MaxValue` since BL-2153) a peer past the cookie exchange can make one handshake reserve gigabytes within the head timeout, by naming many far-ahead `message_seq` values of 16 MiB each. The client's flight is at most `Certificate`, `ClientKeyExchange`, `CertificateVerify` and `Finished`, so the window is a few `message_seq` values; decide its exact size from RFC 6347 section 4.2.2 and ADR-0087, and keep a restarted handshake (BL-779) working. Stand-in: a test can still reorder and overlap fragments within a flight; nothing new to seed, reset or publish on the event stream.

## Acceptance criteria

- [x] A test in `Surl.Dtls.UnitTests` shows a fragment far past `NextMessageSeq` is dropped and does not count against the limit.
- [x] A test shows a client flight with a client certificate still completes when its messages arrive out of order.
- [x] `Cryptography/Surl.Dtls.UnitLibrary/CLAUDE.md` states which `message_seq` values are buffered.
- [x] `dotnet build -warnaserror` is clean and the fast tests pass.

## Notes

- Window (ADR-0087 amendment, BL-2170): with S the verified hello's `message_seq`, S+1 to S+2, or S+1 to S+4
  after `CertificateRequest`; fixed, not sliding. Past it: `DtlsHandshakeFragmentOutcome.PastTheFlight`,
  dropped with nothing reserved. `DtlsHandshakeReassembler` defaults to four (the longest client flight).
- Review found that `NextMessageSeq` wrapped from 65535 to 0 and a peer-chosen hello `message_seq` could
  reopen buffering; it is now an `int` that never wraps.
- `touches` gained `Surl.Extended.Protocol.Coap.UnitTests` (its test DTLS client reassembles the server's
  five-message flight and now asks for every `message_seq`; `Surl.Composition.UnitTests` links that file
  and needs no edit) and ADR-0087 (the amendment). No task in Doing named either.
- Pipeline: plan, tests and implementation were done in the session (a two-file change); tests were seen
  failing first; `code-reviewer` reviewed. No conformance stage: upstream curl has no `coaps`.
- Tests: `Surl.Dtls.UnitTests` 294 passed; the whole fast run passed.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. DTLS handshake fragments past the client's next flight are dropped and reserve no memory.
