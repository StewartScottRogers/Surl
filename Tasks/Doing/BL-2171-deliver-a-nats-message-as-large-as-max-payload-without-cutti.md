---
id: BL-2171
title: Deliver a NATS message as large as max_payload without cutting off a subscriber that is reading
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests, Documentation/Planning/Decisions/ADR-0113-how-the-nats-server-answers-nats-and-natss.md]
requirement: NFR-014
created: 2026-11-28
completed:
---
# BL-2171 — Deliver a NATS message as large as max_payload without cutting off a subscriber that is reading

## Goal

A NATS subscriber that is reading receives one delivery as large as the advertised `max_payload`, instead of being cut off with `-ERR 'Slow Consumer'`.

## Context

Found by reading the code while working BL-2150 (2026-11-28); not reproduced by a run. In `Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary`, `NatsOutbox.Enqueue` overflows once the queued bytes exceed `NatsServerOptions.MaxPendingBytes` (64 MiB, ADR-0113 decision 7), even from an empty queue. The bus's default bound is 100 MiB, so `--max-message 0`, or any `--max-message` above 64 MiB, advertises payloads a NATS subscriber cannot receive; another protocol can publish one too. Related: `NatsMessageLine.Encode` adds `head.Length + headerBlock.Length + payload.Length + 2` as `int`, which overflows for a payload near `Array.MaxLength - 2` (both limits off). Decide, by the NATS server's documented `max_pending` behaviour, whether `max_payload` is capped at what the outbox can carry (message line and headers included) or one delivery may exceed the pending bound, and amend ADR-0113. Stand-in: a test publishes a large message over another protocol and receives it over NATS.

## Acceptance criteria

- [ ] A dated amendment of ADR-0113, marked "Decided by Claude under Stewart's delegation", states the rule and the alternative rejected.
- [ ] A test with a small `NatsServerOptions.PendingBytesLimit` shows a reading subscriber receives a delivery of exactly the advertised `max_payload`.
- [ ] A test shows a subscriber that does not read is still cut off.
- [ ] A test shows a delivery whose message line and body do not fit in one array is never an `OverflowException`, without allocating that much.
- [ ] `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests -warnaserror` is clean and the fast tests pass.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
