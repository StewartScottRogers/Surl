---
id: BL-2174
title: Carry receipt-id on the STOMP ERROR for a bad content-length or a missing body NUL
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests]
requirement: NFR-014
created: 2026-11-28
completed:
---
# BL-2174 — Carry receipt-id on the STOMP ERROR for a bad content-length or a missing body NUL

## Goal

The `stomp` and `stomps` broker's `ERROR` `Malformed frame` for a bad `content-length`, or for no NUL after a `content-length` body, carries `receipt-id` when the frame carried `receipt` (ADR-0118 decision 6).

## Context

Noticed while working BL-2169. `StompFrameReader.ReadFrameAsync` has read every header, `receipt` included, before `ContentLength` and `ReadCountedBodyAsync` throw `Malformed(...)`, which passes no receipt. BL-2169 passes the receipt to the `Frame too large` refusal only.

## Acceptance criteria

- [ ] A server test shows `ERROR` `Malformed frame` with `receipt-id` for a SEND carrying `receipt` and `content-length:x`.
- [ ] A server test shows the same for a SEND carrying `receipt` whose `content-length` body is not followed by a NUL.
- [ ] `dotnet build -warnaserror` is clean, the fast tests pass, and the STOMP library keeps 100% line and branch coverage.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
