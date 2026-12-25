---
id: BL-3010
title: Keep a partly read TLS record when a read is cancelled
priority: High
assignee: Claude
pipeline: direct
depends-on: []
touches: [Cryptography/Surl.Tls13Stream.UnitLibrary, Cryptography/Surl.Tls13Stream.UnitTests, Cryptography/Surl.TlsSrp.UnitLibrary, Cryptography/Surl.TlsSrp.UnitTests]
requirement: none
created: 2026-12-24
completed:
---
# BL-3010 — Keep a partly read TLS record when a read is cancelled

## Goal

A read cancelled inside a TLS record loses no byte: the next read of the same stream carries on with that record.

## Context

Curl confirmed on 2026-12-25 that its own TLS layers lost a partly read record when a read was cancelled (found by BL-2994). Reading Surl's code shows the same shape: `Tls13RecordReader.ReadAsync` and `FillAsync` keep the header, the body and how much is filled in locals, and so does `TlsRecordReader.ReadAsync`. What the port does is only the hint of where to look, not evidence about Surl (ADR-0003).

Not known: whether anything in Surl cancels a read and then reads the same stream again, for example an idle or poll timeout, a race between a client's bytes and a server push, or a WebSocket or MASQUE relay. If nothing does, no client was ever harmed, and the Notes must say so. `SslStream` is .NET's own and not in scope, but a caller that reuses one after a cancelled read is a fault to file.

## Acceptance criteria

- [ ] For each of the two readers, tests that failed before the fix cancel a read inside the header and inside the body, then read the whole record.
- [ ] The Notes say which places in Surl cancel a read and go on using the stream, or that none do and how that was checked.
- [ ] Changed libraries have 100% line and branch coverage, measured before this box is ticked.

## Notes

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
