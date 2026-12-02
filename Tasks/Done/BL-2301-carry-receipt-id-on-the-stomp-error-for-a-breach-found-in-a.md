---
id: BL-2301
title: Carry receipt-id on the STOMP ERROR for a breach found in a header line
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Documentation/Conformance/Extended/Stomp.md]
requirement: NFR-014
created: 2026-11-29
completed: 2026-12-02
---
# BL-2301 — Carry receipt-id on the STOMP ERROR for a breach found in a header line

## Goal

The `stomp` and `stomps` broker's `ERROR` for a breach found in a header line carries `receipt-id` when a `receipt` header was read before that line (ADR-0118 decision 6).

## Context

Noticed while working BL-2174. `StompFrameReader.ReadHeadersAsync` throws `Header line too long`, `Too many headers` and `Malformed frame` (no colon, undefined escape, invalid UTF-8) without a receipt, even when an earlier header of the same frame was `receipt`. A `receipt` after the breaching line is never read, so it cannot be echoed.

## Acceptance criteria

- [x] Server tests show `ERROR` `Malformed frame` with `receipt-id` for a SEND whose `receipt` header precedes a header line without a colon, one with an undefined escape, and one that is not valid UTF-8.
- [x] Server tests show the same `receipt-id` on `Too many headers` and `Header line too long` after a `receipt` header.
- [x] The `StompFrameReader` remarks and the library's `CLAUDE.md` say which ERRORs carry `receipt-id`.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the STOMP library keeps 100% line and branch coverage.

## Notes

- Decided: the reader catches a breach thrown while reading header lines and rethrows it with the `receipt` read so far (`StompProtocolViolationException.WithReceipt`); a breach in the command line names none. No ADR needed: ADR-0118 decision 6 already says ERROR carries receipt-id.

## Log

- 2026-11-29: Created.
- 2026-12-02: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Header-line breaches carry receipt-id
