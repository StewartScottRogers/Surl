---
id: BL-2165
title: Redeclare an AMQP 1.0 subscription queue whose first bind is refused
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2164]
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-29
---
# BL-2165 — Redeclare an AMQP 1.0 subscription queue whose first bind is refused

## Goal

An AMQP 1.0 durable or shared attach whose subscription queue was replaced between the container's declare
and its bind declares it once more and binds, or answers what now holds the name.

## Context

- Split from BL-2011 (timed out at the run's time limit). After BL-2164 the bus takes a described queue's
  first filter only from a connection that declared it naming its description (ADR-0146 Amendment 13,
  BL-2163), so a queue deleted and made again between `DeclareBindAndConsume`'s declare and bind refuses
  the bind with `AccessDenied`.
- BL-2011's run wrote this in the stash "darkfactory BL-2011 20261128-060304". Find its index N with
  `git stash list` (match the message), then:
  - `git diff "stash@{N}^" "stash@{N}" -- Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary/Amqp1ContainerConnection.Subscriptions.cs | git apply`
    (`DeclareSubscriptionQueue`, `BindDeclaredQueue`: on `AccessDenied`, declare again and bind once more).
  - `git diff "stash@{N}^" "stash@{N}" -- Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary/CLAUDE.md | git apply`
    (the durable and shared subscriptions paragraph states the bus's rule and drops "one another client
    bound further is `amqp:unauthorized-access`").
  - From `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests/Amqp1ContainerConnectionTests.NonDurableShared.cs`,
    add the stash's two new tests with the Edit tool (BL-2164 already took the file's first hunk; see them
    with `git diff "stash@{N}^" "stash@{N}" -- <that path>`):
    `ServeAsync_SubscriptionQueueMadeAgainWithItsDescriptionBetweenTheDeclareAndTheBind_IsDeclaredOnceMoreAndConsumed`
    and `ServeAsync_SubscriptionQueueReplacedWithAnotherDescriptionBetweenTheDeclareAndTheBind_IsRefusedResourceLockedAndStays`.
    They call a `BusActingOnEachDeclare(queueName, ...)` helper; if the test class has only
    `BusActingOnEachDeclareOfTheNonDurableSharedQueue`, generalise it.
- Check the method stays at cyclomatic complexity 10 or less and the refusal after the redeclare still
  deletes a non-durable queue (Amendment 4 item 5).

## Acceptance criteria

- [x] `Surl.Extended.Protocol.Amqp1.UnitTests`: a durable and a non-durable shared subscription queue made again with its own description between the declare and the bind is declared once more and its attach consumes the next publish.
- [x] `Surl.Extended.Protocol.Amqp1.UnitTests`: one replaced with another description between the declare and the bind is refused `amqp:resource-locked` and the other queue stays.
- [x] The Amqp1 library `CLAUDE.md` states the bus's one-filter rule and no longer says another client's further binding is `amqp:unauthorized-access`.
- [x] `dotnet build -warnaserror` is clean, the fast tests are green, and `Surl.Extended.Protocol.Amqp1.UnitLibrary` keeps 100% line and branch coverage.

## Notes

- Written from this task's description and ADR-0146 Amendment 13 item 2, which already decides the
  behaviour, so no new ADR. The BL-2011 stash was not used: `git stash list` is denied in a lane.
- `Amqp1ContainerConnection`: `DeclareSubscriptionQueue` declares; `BindQueueDeclaringOnceMoreIfRefused`
  binds and, on `AccessDenied`, declares and binds once more. It is the method the Context calls
  `BindDeclaredQueue`, renamed after review because that name hid the second declare. The delete of a
  non-durable queue after a refusal is unchanged and covers the refusals after the redeclare.
- New tests in `Amqp1ContainerConnectionTests.NonDurableShared.cs` (durable, durable shared, non-durable
  shared; six rows, all failing before the fix).
- Gates: build with warnings as errors clean, format check clean, fast tests 31583 passed, 3 skipped;
  the Amqp1 library 100% line and branch, no failing member (`Measure-CodeQuality.ps1`). No conformance
  run: upstream curl cannot speak AMQP 1.0 (ADR-0083).
- The change is small and already decided, so it was planned and implemented in the session; the review
  stage ran as `code-reviewer` (nothing blocking).
- Follow-ups filed: BL-2286 (queue made again between the bind and the consume) and BL-2287 (queue with
  no description takes the name between the declare and the bind and is left bound).

## Log

- 2026-11-28: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. An AMQP 1.0 subscription attach whose queue was made again before its bind declares and binds once more, or is refused for what now holds the name
