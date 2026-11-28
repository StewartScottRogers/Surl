---
id: BL-2171
title: Deliver a NATS message as large as max_payload without cutting off a subscriber that is reading
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests, Documentation/Planning/Decisions/ADR-0113-how-the-nats-server-answers-nats-and-natss.md, Documentation/Conformance/Extended/Nats.md, Documentation/Planning/Decisions/README.md]
requirement: NFR-014
created: 2026-11-28
completed: 2026-11-28
---
# BL-2171 — Deliver a NATS message as large as max_payload without cutting off a subscriber that is reading

## Goal

A NATS subscriber that is reading receives one delivery as large as the advertised `max_payload`, instead of being cut off with `-ERR 'Slow Consumer'`.

## Context

Found by reading the code while working BL-2150 (2026-11-28); not reproduced by a run. In `Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary`, `NatsOutbox.Enqueue` overflows once the queued bytes exceed `NatsServerOptions.MaxPendingBytes` (64 MiB, ADR-0113 decision 7), even from an empty queue. The bus's default bound is 100 MiB, so `--max-message 0`, or any `--max-message` above 64 MiB, advertises payloads a NATS subscriber cannot receive; another protocol can publish one too. Related: `NatsMessageLine.Encode` adds `head.Length + headerBlock.Length + payload.Length + 2` as `int`, which overflows for a payload near `Array.MaxLength - 2` (both limits off). Decide, by the NATS server's documented `max_pending` behaviour, whether `max_payload` is capped at what the outbox can carry (message line and headers included) or one delivery may exceed the pending bound, and amend ADR-0113. Stand-in: a test publishes a large message over another protocol and receives it over NATS.

## Acceptance criteria

- [x] A dated amendment of ADR-0113, marked "Decided by Claude under Stewart's delegation", states the rule and the alternative rejected.
- [x] A test with a small `NatsServerOptions.PendingBytesLimit` shows a reading subscriber receives a delivery of exactly the advertised `max_payload`.
- [x] A test shows a subscriber that does not read is still cut off.
- [x] A test shows a delivery whose message line and body do not fit in one array is never an `OverflowException`, without allocating that much.
- [x] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests -warnaserror` is clean and the fast tests pass.

## Notes

- Decision (ADR-0113 amendment 1): one entry at a time may pass the 64 MiB pending bound uncounted; the next entry past
  the bound while it waits is `'Slow Consumer'`. A connection holds at most 64 MiB plus one entry. `max_payload` is not
  capped at the pending bound; its array cap is now `Array.MaxLength - 65536` (was `- 2`) to leave room for the message
  line. A delivery that still does not fit in one array is noted in the exchange log, not sent and not counted.
- "Exempt only an entry that finds the outbox empty" was not taken: a `+OK` or `PING` waiting ahead of the delivery
  would still cut off a reading subscriber.
- NATS's configuration page (read 2026-11-28) says `max_payload` "must be equal or smaller to the `max_pending` value";
  why surl does not cap it that way is in the amendment.
- The bus copies a published payload, so the connection-level test of an over-long delivery lowers the new internal
  `NatsServerOptions.LongestDeliveryBytes`; `NatsMessageLineTests` covers real array sizes with unallocated spans.
- Added to `touches`: `Documentation/Conformance/Extended/Nats.md` (row `Nats:Surl-Limits-1` described the old bound)
  and `Documentation/Planning/Decisions/README.md` (ADR-0113's index row). No task in Doing named either.
- Verified: `dotnet build -warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests 31028 passed and
  3 skipped across 83 assemblies, `Measure-CodeQuality.ps1` for the NATS library 100% line and branch, 0 failing members.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A reading NATS subscriber receives a delivery of max_payload or more past the pending bound (ADR-0113 amendment 1)
