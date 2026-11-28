---
id: BL-2164
title: Keep a described bus queue to its one filter, bound by its declarer, with no unbind
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2163]
touches: [Protocols/Messaging/Surl.MessageBus.UnitLibrary, Protocols/Messaging/Surl.MessageBus.UnitTests, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-11-28
completed: 2026-11-28
---
# BL-2164 — Keep a described bus queue to its one filter, bound by its declarer, with no unbind

## Goal

A queue carrying a subscription description holds only messages its own topic filter copied in, whatever
other clients try to bind to it or unbind from it.

## Context

- Split from BL-2011 (timed out at the run's time limit); the rule is ADR-0146 Amendment 13 (BL-2163).
  Read BL-2011's Notes (now in `Tasks/Deferred`) for why: `BindQueue` judged only `sub` on the filter and
  `UnbindQueue` nothing, so an AMQP 0-9-1 `queue.bind`/`queue.unbind` could feed or starve a kept
  subscription.
- BL-2011's run wrote almost all of this in the stash "darkfactory BL-2011 20261128-060304"; what it had
  not done is build, run the tests and measure coverage. Find the stash's index N with `git stash list`
  (match the message). Take the tracked files with
  `git diff "stash@{N}^" "stash@{N}" -- <path> | git apply`, for each of:
  - `Protocols/Messaging/Surl.MessageBus.UnitLibrary/BusConnection.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitLibrary/CLAUDE.md`
  - `Protocols/Messaging/Surl.MessageBus.UnitLibrary/MessageBus.Queues.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitLibrary/MessageBus.SeedResetSnapshot.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitLibrary/MessageBus.SubscriptionQueues.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitLibrary/NamedQueue.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitTests/MessageBusSubscriptionQueueTests.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitTests/PersistedBusFixture.cs`
  - `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests/Amqp1ContainerConnectionTests.Subscriptions.cs`
    (rewrites `ServeAsync_SubscriptionAnotherClientBoundFurther_...`, which this rule breaks, to expect the
    refused bind and unbind and a resumed attach)

  and the untracked ones with `git show "stash@{N}^3:<path>" > <path>`, for each of:
  - `Protocols/Messaging/Surl.MessageBus.UnitTests/MessageBusSubscriptionQueueBindingTests.cs`
  - `Protocols/Messaging/Surl.MessageBus.UnitTests/PersistedBusFixture.DescribedQueue.cs`
- Also take only the first hunk of
  `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests/Amqp1ContainerConnectionTests.NonDurableShared.cs`
  from the stash (`git diff "stash@{N}^" "stash@{N}" -- <that path>` shows it): in
  `ServeAsync_NonDurableSharedAttachRefusedAfterItsQueueWasDeclared_LeavesNothingOnTheBus` the host
  redeclares the queue with its description before binding, since only a declarer may bind first. Add it
  with the Edit tool; leave the stash's two new tests in that file to BL-2165, which needs the container
  change to pass them.
- The AMQP 1.0 container itself declares and binds on one connection, so its attaches keep working
  without BL-2165; run the Amqp1 tests to confirm.

## Acceptance criteria

- [x] `Surl.MessageBus.UnitTests`: a second, different filter bound to a described queue is refused and changes nothing, and no unbind removes a described queue's filter.
- [x] `Surl.MessageBus.UnitTests`: declaring a described queue and binding its filter, once or again, still succeeds, and a queue with no description binds and unbinds as before.
- [x] The known limit about an unbound filter's messages is gone from `Surl.MessageBus.UnitLibrary/CLAUDE.md` and the rule is stated there.
- [x] `dotnet build -warnaserror` is clean, the fast tests are green (the Amqp1 tests included), and `Surl.MessageBus.UnitLibrary` keeps 100% line and branch coverage.

## Notes

Lane 6, 2026-11-28:

- Written fresh, not taken from the BL-2011 stash: `git stash list` was denied by this run's permission
  settings, and the stash was not read by another route. Built from ADR-0146 Amendment 13 and BL-2011's
  design notes. BL-2165's Context also points at that stash; the same may apply there.
- A declarer record is cleared only when the queue's description changes (and goes with the queue and
  the connection), so a restore keeping the description keeps it, as Amendment 13 item 2 reads.
- The Amqp1 library `CLAUDE.md` still says "one another client bound further is
  `amqp:unauthorized-access`", now reachable only through loaded queue files. BL-2165 owns that fix and
  the file is outside this task's `touches`.
- Review found no defect; its three small notes are applied. The missing AMQP 0-9-1 403 test is BL-2173.
- Measured: `Surl.MessageBus.UnitLibrary` 100% line and branch, 0 failing members; 31040 fast tests
  passed, 0 failed, 3 skipped.

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
- 2026-11-28: Doing -> Done. A described bus queue takes one filter, bound first by a declarer, and no unbind
