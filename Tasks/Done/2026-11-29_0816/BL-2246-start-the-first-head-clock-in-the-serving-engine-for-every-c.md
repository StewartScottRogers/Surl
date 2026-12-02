---
id: BL-2246
title: Start the first head clock in the serving engine for every connection
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2245]
touches: [Foundation/Surl.Core.UnitLibrary, Foundation/Surl.Core.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Application/Surl.Api.UnitTests, Documentation/Wiki/Glossary.md]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2246 — Start the first head clock in the serving engine for every connection

## Goal

Every connection exchange the serving engine opens carries the start of its first head clock, taken after any `accept`-stage delay fault and before an implicit-TLS handshake.

## Context

ADR-0006 Amendment 6 (`Documentation/Planning/Decisions/ADR-0006-hardening-for-internet-facing-use.md`), decisions 1 and 3. A first head is timed with `context.GetFirstHeadTimeLeft()`, later ones with `Limits.HeadTimeout`. Keep any existing clamp for timer delays, applied to the time left.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`, with an `accept` delay of D too (D + T). No new store, event or fault.

Start in `Foundation/Surl.Core.UnitLibrary/ServingEngine.cs`: `FaultThenSecureThenServeAsync` (about line 807), whose two serving paths both call `SecureThenServeAsync` (about line 966), and `CompleteImplicitHandshakeAsync`, which keeps its own handshake clock, started at the same moment. Set `ExchangeContext.FirstHeadClockStartTimestamp` (BL-2245) from the engine's `TimeProvider` after the accept hold and before the handshake. `ServingEngine.Datagrams.cs` stays without it. Tests: `Foundation/Surl.Core.UnitTests/ServingEngineTests.Tls.cs` and the project's `ManualTimeProvider`, which does not override `GetTimestamp` yet.

## Acceptance criteria

- [x] Tests show that a handshake taking S leaves the server `GetFirstHeadTimeLeft()` of T - S, and that a cleartext connection gets the start too, with T left when the server sees it.
- [x] A test with an `accept`-stage delay fault of D shows the server has T left after the hold.
- [x] A test shows a datagram exchange's context has a `null` start.
- [x] A test shows a stalled implicit-TLS handshake still ends at T, as today.
- [x] `dotnet build` is clean, `dotnet test --filter "TestCategory!=Integration"` is green with no new test needing `TestCategory=Integration`, and `Measure-CodeQuality.ps1 -Library Surl.Core.UnitLibrary` shows 100% line and branch coverage and no method past complexity 10.
- [x] The XML docs, and the project's README and `CLAUDE.md` where present, say what the head clock covers; every test clock used with the start timestamp overrides `GetTimestamp` and `TimestampFrequency` so they move with its timers.

## Notes

- `SecureThenServeAsync` sets the start on a copy of the context, so both serving paths (plain and the
  after-bytes drop) get it; the handshake keeps its own clock, started in the same synchronous step.
- Widened `touches` (no task in `Doing` named them): `Surl.Protocol.Abstractions.UnitLibrary` (XML doc and
  `CLAUDE.md` said the engine does not set the start yet), `Documentation/Wiki/Glossary.md` (the same claim) and
  `Surl.Api.UnitTests` (its `ManualTimeProvider` drives the real engine with manual timers, so it now overrides
  `GetTimestamp` and `TimestampFrequency`). Documentation and test-clock edits only there.
- The delay criterion is shown on a cleartext connection (T left after the hold) and on a stalled implicit-TLS
  handshake (ends at D + T). An implicit-TLS handshake that completes after an `Accept` delay fails with
  `InMemoryConnection` (`InvalidOperationException: A read is pending`) because the cancelled watch is not
  awaited: that is BL-2269, already filed, left out of this task and noted there.
- Gates: build 0 warnings; format clean; fast tests 31435 total across 83 assemblies, 0 failed, 3 skipped;
  `Surl.Core.UnitLibrary` 100% line and branch coverage, highest complexity 6, 0 failing members. Review: no
  must-fix items; its three overclaiming doc sentences were corrected. The plan was the ADR amendment, done in
  the session without a separate architect, test-writer or implementer run. Conformance stage skipped: no
  option, exit code or wire byte changed. `Integration` tests were not run.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. Every connection exchange now carries the start of its first head clock, read after any Accept delay and before an implicit-TLS handshake; datagram exchanges carry none.
