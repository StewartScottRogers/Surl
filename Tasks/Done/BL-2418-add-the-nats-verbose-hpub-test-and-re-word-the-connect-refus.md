---
id: BL-2418
title: Add the NATS verbose HPUB test and re-word the CONNECT refusal-delay row
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests, Documentation/Conformance/Extended/Nats.md]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2418 — Add the NATS verbose HPUB test and re-word the CONNECT refusal-delay row

## Goal

NATS-CONNECT-9 and NATS-CONNECT-2 claim only what their tests assert.

## Context

Found by the matrix-assertion audit of 2026-12-05. Rules: add tests only and change no production code; if a new test fails, leave it out, change neither code nor row, and file a task naming the failure.

1. **NATS-CONNECT-9** says `verbose: true` answers HPUB `+OK`; no test sends HPUB under verbose. Add `ServeAsync_VerboseHpub_IsAnsweredOkAfterItsEffect` (`verbose` and `headers` true, `SUB foo 1`, an `HPUB`; assert `+OK`, `+OK`, the HMSG, in that order as the code writes them).
2. **NATS-CONNECT-2** "after the refusal delay": the delay is the authentication policy's. Re-word to "after the policy's refusal delay (Surl.Authentication)".

## Acceptance criteria

- [x] The HPUB test exists, passes and is cited in NATS-CONNECT-9.
- [x] NATS-CONNECT-2 attributes the delay to the policy.
- [x] No production file changes.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. NATS verbose HPUB test added and cited; CONNECT-2 attributes delay to the policy
