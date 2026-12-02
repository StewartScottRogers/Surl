---
id: BL-2273
title: Cut off the MQTT 5 login check and CONNACK writes at the head timeout
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Mqtt5.UnitTests, Documentation/Planning/Decisions/ADR-0093-how-the-mqtt-5-broker-answers-mqtt5-mqtt5s-and-mqtt5-ws.md, Documentation/Planning/Decisions/README.md]
requirement: NFR-012
created: 2026-11-29
completed: 2026-11-29
---
# BL-2273 — Cut off the MQTT 5 login check and CONNACK writes at the head timeout

## Goal

On `mqtt5`, `mqtt5s` and `mqtt5+ws`, a connection whose `CONNACK` is not written by the first head clock's deadline is closed, whatever it was waiting for.

## Context

ADR-0093's limits table says `--head-timeout` runs from accept to `CONNACK` `0x00`, enhanced authentication included, and past it the connection closes with no bytes. Found by review during BL-2240: `Mqtt5BrokerConnection` passes the head deadline (`headToken`) only to the packet reads and the takeover wait. `CheckLoginAsync`, `Mqtt5EnhancedAuthentication.StepAsync` and the writes of each `AUTH` challenge and of the `CONNACK` take `context.CancellationToken`, so a login delay, or a client that stops reading, is bounded only by the idle timeout and `--max-time`.

Settle, and record in an ADR if it amends ADR-0093 or ADR-0006: what the failed-login delay does when it passes the deadline, and how a refusing `CONNACK`'s own one-second write deadline (ADR-0006 section 5, `Mqtt5BrokerConnection.Farewell.cs`) sits beside the head deadline. A session already opened when the `CONNACK` write is cut off must be closed and its client unregistered, as the `catch` in `AcknowledgeConnectAsync` does.

Stand-in: with a short `--head-timeout`, the drop time is exact on the injected `TimeProvider`.

## Acceptance criteria

- [x] A test on the injected clock shows a password login check still waiting at the deadline ends the connection with no bytes and a note naming the head timeout.
- [x] A test shows the same for an enhanced authentication step still waiting at the deadline.
- [x] A test shows an `AUTH` challenge or accepting `CONNACK` write still blocked at the deadline ends the connection, with the session closed and the client identifier no longer connected.
- [x] A test shows an exchange cancelled during the login check is not noted as a head timeout.
- [x] The XML docs of `Mqtt5Broker` and the project's `CLAUDE.md` say the deadline covers the login check and the writes.
- [x] `dotnet build` is clean, the fast tests are green, and `Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Mqtt5.UnitLibrary` shows 100% line and branch coverage.

## Notes

Decided by Claude under Stewart's delegation, recorded as an amendment to ADR-0093 decision 8:

- A failed login's delay that passes the deadline is cut off: no refusing `CONNACK`, closed with the head-timeout note. Rejected: finishing the delay past the deadline.
- A refusing `CONNACK` is bounded by the earlier of its one-second write deadline and the head deadline. `DISCONNECT` is unchanged.
- A login answered past the deadline by a check that ignored cancellation registers no client, so it takes no session over.
- A login cut off before its verdict gets no login note in the exchange log, as when the exchange is cancelled; the policy publishes its login event before its delay. Not filed as follow-up work: the broker has no verdict to note.

Pipeline: the change is small, so plan, tests, implementation and documents were done in the session; `code-reviewer` reviewed it. Its must-fix (the `mqtt5+ws` `101` write was outside the deadline) and the racy new WebSocket test were fixed; its login-note point is the last decision above. Conformance stage skipped: upstream curl does not speak `mqtt5`, and no option, exit code or packet byte changed.

`Documentation/Planning/Decisions/ADR-0093-...md` and that folder's `README.md` were added to `touches` for the amendment and its index row; no task in Doing named either.

Verified 2026-11-29: `dotnet build -warnaserror` clean, `dotnet format --verify-no-changes` clean, fast tests green (31530 passed, 3 skipped), library 100% line and 100% branch, 0 failing members.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. mqtt5, mqtt5s and mqtt5+ws close a connection whose CONNACK is not written by the head deadline, during the login check, SASL steps and writes too
