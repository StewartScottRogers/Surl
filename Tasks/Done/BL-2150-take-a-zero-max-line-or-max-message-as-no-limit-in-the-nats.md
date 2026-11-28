---
id: BL-2150
title: Take a zero --max-line or --max-message as no limit in the NATS server
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests]
requirement: NFR-014
created: 2026-11-28
completed: 2026-11-28
---
# BL-2150 — Take a zero --max-line or --max-message as no limit in the NATS server

## Goal

With `--max-line 0` the `nats` and `natss` server holds no control-line limit, and with `--max-message 0` its payload bound is the next bound that applies, never 0 (ADR-0006 section 1). This task changes nothing in `Documentation/Product/Requirements.md`; BL-2157 re-states NFR-014 to NFR-016.

## Context

Found while working BL-2120 (2026-11-28), in `Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitLibrary`:

- `NatsControlLineReader.ThrowIfOverLimit` throws when `lineBytes > maxLineBytes`, so 0 refuses every line.
- `NatsServer.ServeAsync` sets `maxPayload` to `Math.Min(Math.Min(context.Limits.MaxMessageBytes, bus.MaxMessageBytes), Array.MaxLength - 2)`, so `--max-message 0` advertises `max_payload` 0 in `INFO` and refuses every non-empty publish.

ADR-0113 decision 7 gives the bound as the smaller of `--max-message` and the bus's `MaxMessageBytes`; with `--max-message` 0 that is the bus's bound (`Surl.Composition` maps `--max-filesize 0` to `long.MaxValue`), still capped at `Array.MaxLength - 2`. `INFO` advertises the bound in force. With no line limit the reader's buffer doubling must not overflow `int`. Apply the same guard to any other use of these limits in the project. Stand-in: a test that turns a limit off publishes a large message through the shared message bus; nothing new to seed, reset or publish on the event stream.

## Acceptance criteria

- [x] A test in `NatsControlLineReaderTests` reads a control line longer than 8192 bytes with a line limit of 0.
- [x] A server test with `MaxMessageBytes` 0 shows `INFO`'s `max_payload` is the smaller of the bus's `MaxMessageBytes` and `Array.MaxLength - 2`, and that a `PUB` longer than 1048576 bytes is accepted.
- [x] A server test with `MaxMessageBytes` 0 and a small bus bound still answers `-ERR 'Maximum Payload Violation'` for a publish past the bus bound.
- [x] The existing tests for non-zero limits still pass, `dotnet build Protocols/Messaging/Surl.Extended.Protocol.Nats.UnitTests -warnaserror` is clean, and the fast tests pass with no `TestCategory=Integration` needed.

## Notes

- Plan (`protocol-architect`): `NatsControlLineReader` holds an effective line limit, `Array.MaxLength` when `--max-line`
  is 0 and never above it, so a line is refused before the buffer would have to outgrow one array and no new branch is
  unreachable; `GrownBufferBytes` caps the buffer's doubling there (the old `Length * 2` overflowed `int` past 2^30,
  payload reads included). `NatsServer` treats `MaxMessageBytes` 0 as no bound of its own. No new ADR: ADR-0006
  section 1 and ADR-0113 decision 7 already decide it. The bus's own `MaxMessageBytes` is taken literally.
- Tests: `NatsControlLineReaderTests.ReadLineAsync_NoLineLimit_ReadsALineLongerThan8192Bytes` and
  `GrownBufferBytes_Doubling_StopsAtWhatOneArrayHolds`;
  `NatsServerTests.ServeAsync_NoMaxMessage_InfoMaxPayloadIsTheBusBoundCappedAtOneArray`;
  `NatsServerConnectionTests.ServeAsync_NoMaxMessage_APubLongerThanTheDefaultLimitReachesTheBus` and
  `ServeAsync_NoMaxMessage_PubOverTheBusBound_IsMaximumPayloadViolationAndClosed`.
- Stages: the implementation (a few lines, as planned) and its doc comments and library `CLAUDE.md` were edited in the
  session rather than delegated to `protocol-implementer` and `align-and-document`, to keep the run short.
  `conformance-auditor` was not run: upstream curl speaks no NATS (ADR-0083). `code-reviewer`: nothing to fix.
- Gates: `dotnet build -warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests of the whole
  solution green (NATS project 234 of 234). No integration tests run; no integration-level code changed.
- Follow-ups: BL-2171 (a delivery over the 64 MiB outbox bound is cut off as a slow consumer), BL-2172 (the reader
  rescans a long line after every read).

## Log

- 2026-11-28: Created.
- 2026-11-28: Renumbered from BL-2128 to BL-2150; an archived task holds BL-2128.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A zero --max-line or --max-message is no limit in the nats and natss server
