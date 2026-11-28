---
id: BL-2138
title: Decide the write deadline of the NATS and STOMP slow-consumer errors
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions]
requirement: NFR-017
created: 2026-11-28
completed: 2026-11-28
---
# BL-2138 — Decide the write deadline of the NATS and STOMP slow-consumer errors

## Goal

The decision records agree on how long the NATS and STOMP servers may take to write their slow-consumer error before closing.

## Context

Found while working BL-2120 (2026-11-28). ADR-0006 section 5 and NFR-017 give a refusal for a limit a write deadline of one second. ADR-0113 (decision 7 and the paragraph "The slow consumer's `-ERR` is bounded") gives `-ERR 'Slow Consumer'` 5 seconds, and `NatsServerOptions.SlowConsumerErrorTimeout` is 5 s; ADR-0118 decision 8 and `StompServerOptions.SlowConsumerErrorTimeout` (5 s) are STOMP's twin for `Resource limit exceeded`. Decide by the standing rules (root `CLAUDE.md`, "Decisions"): either the slow-consumer error is a named exception to ADR-0006 section 5 (a consumer that is slow by definition), or both servers use one second. BL-2140 (NATS) and BL-2141 (STOMP) apply the answer. Stand-in: a test that forces a slow consumer needs one stated time, on the injected `TimeProvider`, after which the connection closes.

## Acceptance criteria

- [x] A dated amendment of ADR-0006, marked "Decided by Claude under Stewart's delegation", states the slow-consumer error's write deadline for `nats`, `natss`, `stomp` and `stomps`, with the alternative rejected and why.
- [x] ADR-0113 and ADR-0118 state the same number, amended where it changed, and ADR-0006's header links the amendment.
- [x] The amendment says in one sentence for each of the NATS and STOMP servers what its code must do, which is what BL-2140 and BL-2141 build.
- [x] No file outside `Documentation/Planning/Decisions` and this task file changes.

## Notes

- Decided: one second, no exception (ADR-0006 amendment 3). A consumer with 64 MiB already unwritten gains nothing from four more seconds, one number keeps NFR-017 without an exception, and nothing but each server's own unit test reads the five-second constant.
- ADR-0118 never named a time; the five seconds were only in `StompServerOptions.SlowConsumerErrorTimeout`. The amendment says so, and ADR-0118 now states one second.
- Also decided: the STOMP linger does not follow an `ERROR` that missed its write deadline (as ADR-0024 decision 1 does for HTTP's drain), so a stalled client's exchange ends at one second, which BL-2141's first criterion needs. A written `ERROR` still gets the linger.
- The code still waits five seconds until BL-2140 and BL-2141; each amended record says so. Those two tasks should drop that wording from their project `CLAUDE.md` files' "(5 s)" as they change the constants. The "still waits five" sentences in the ADRs are dated to this amendment and BL-2143 or a later docs pass may trim them.
- No `.cs` or project file changed. `dotnet build`: 0 warnings, 0 errors; fast tests: no failures.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. ADR-0006 amendment 3: the nats and stomp slow-consumer errors have the one-second write deadline; ADR-0113 and ADR-0118 say the same; BL-2140 and BL-2141 build it
