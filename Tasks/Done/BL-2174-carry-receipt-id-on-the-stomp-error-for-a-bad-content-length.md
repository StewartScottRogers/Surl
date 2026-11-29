---
id: BL-2174
title: Carry receipt-id on the STOMP ERROR for a bad content-length or a missing body NUL
priority: Low
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Stomp.UnitTests, Documentation/Conformance/Extended/Stomp.md]
requirement: NFR-014
created: 2026-11-28
completed: 2026-11-29
---
# BL-2174 — Carry receipt-id on the STOMP ERROR for a bad content-length or a missing body NUL

## Goal

The `stomp` and `stomps` broker's `ERROR` `Malformed frame` for a bad `content-length`, or for no NUL after a `content-length` body, carries `receipt-id` when the frame carried `receipt` (ADR-0118 decision 6).

## Context

Noticed while working BL-2169. `StompFrameReader.ReadFrameAsync` has read every header, `receipt` included, before `ContentLength` and `ReadCountedBodyAsync` throw `Malformed(...)`, which passes no receipt. BL-2169 passes the receipt to the `Frame too large` refusal only.

## Acceptance criteria

- [x] A server test shows `ERROR` `Malformed frame` with `receipt-id` for a SEND carrying `receipt` and `content-length:x`.
- [x] A server test shows the same for a SEND carrying `receipt` whose `content-length` body is not followed by a NUL.
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the STOMP library keeps 100% line and branch coverage.

## Notes

- Fix: `StompFrameReader.ContentLength` and `ReadCountedBodyAsync` pass the frame's `receipt` to `Malformed`.
- No new ADR: ADR-0118 decision 6 already requires `receipt-id` when the frame at fault carried `receipt`.
- The `/feature` stages were run in the session, without subagents, because the change is a few
  lines: both tests were seen failing before the fix; the review was a self-review of the diff.
  Upstream curl does not speak `stomp` (ADR-0083), so the STOMP specification and ADR-0118 judge it.
- Added `Documentation/Conformance/Extended/Stomp.md` to `touches` to name the two tests under
  `STOMP12-ContentLength-4`; no task in Doing names that file.
- Verified 2026-11-29: build clean, `dotnet format --verify-no-changes` clean for both STOMP
  projects, whole fast suite passed (STOMP: 225 tests), STOMP library 100% line, 100% branch,
  0 failing members.
- Follow-up filed: BL-2300 (breaches found in a header line still carry no `receipt-id`).

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. The STOMP ERROR Malformed frame for a bad content-length or a missing body NUL carries receipt-id
