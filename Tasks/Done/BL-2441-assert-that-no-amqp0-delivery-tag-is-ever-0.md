---
id: BL-2441
title: Assert that no Amqp0 delivery tag is ever 0
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp0.UnitTests, Documentation/Conformance/Extended/Amqp0.md]
requirement: none
created: 2026-12-06
completed: 2026-12-06
---
# BL-2441 — Assert that no Amqp0 delivery tag is ever 0

## Goal

Amqp0:Basic-delivery-tag-1's "never 0" is asserted by a test.

## Context

`Documentation/Conformance/Extended/Amqp0.md` row Amqp0:Basic-delivery-tag-1 claims delivery tags are per channel, from 1, never 0, one sequence for deliveries and `get-ok` (AMQP 0-9-1 section 1.8.3.13, delivery-tag: "The server MUST NOT use a zero value for delivery tags"). Its cited tests show tag 1 first on each channel and one sequence, but none asserts that a tag after a channel reopen, a `basic.recover` redelivery or a `get-ok` on a fresh channel is never 0. Add a test in `Amqp0BrokerConnectionTests` that drives deliveries, a `get-ok`, a redelivery and a channel close-and-reopen and asserts every delivery tag read is greater than 0.

Found by the matrix-assertion audit of 2026-12-05; the row now names this gap instead of claiming it. Rules: add tests only and change no production code. If the new test fails, leave it out, change neither code nor row, and file a task naming the failure. Every expected value comes from the protocol's specification and the ADRs; a Curl-port live test is never proof (ADR-0083).

## Acceptance criteria

- [x] A test asserting every delivery tag over deliveries, `get-ok`, a redelivery and a reopened channel is greater than 0 exists, passes, and is cited in Amqp0:Basic-delivery-tag-1, whose "never 0" is no longer unasserted.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-06: Created.
- 2026-12-06: Backlog -> Doing.
- 2026-12-06: Doing -> Done. A test asserts every Amqp0 delivery tag over deliveries, get-ok, a recover redelivery and a reopened channel is greater than 0; cited in Amqp0:Basic-delivery-tag-1
