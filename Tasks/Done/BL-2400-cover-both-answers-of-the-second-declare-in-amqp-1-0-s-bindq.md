---
id: BL-2400
title: Cover both answers of the second declare in AMQP 1.0's BindQueueDeclaringOnceMoreIfRefused
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary, Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2400 — Cover both answers of the second declare in AMQP 1.0's BindQueueDeclaringOnceMoreIfRefused

## Goal

`Measure-CodeQuality.ps1 -Library Surl.Extended.Protocol.Amqp1.UnitLibrary` reports 100% line and 100% branch
coverage, up from 100% line and 99.94% branch.

## Context

Coverage audit of `factory/phase-1` at 224e673a3 (2026-12-05, `Measure-CodeQuality.ps1`, fast tests):

| Member | Declared at | Cx | CRAP | Branch % | Partly covered line |
| --- | --- | ---: | ---: | ---: | --- |
| `Amqp1ContainerConnection.BindQueueDeclaringOnceMoreIfRefused` | `Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitLibrary/Amqp1ContainerConnection.Subscriptions.cs:135` | 3 | 3 | 75 | 143: 1 of 2 |

- Line 143: `return declared == MessageBusOutcome.Succeeded ? busConnection.BindSubscriptionQueue(...) : declared;`.
  Lines 137 to 142 are covered (the first bind refused `AccessDenied`, then the second declare); only one answer of
  that declare is ever seen.
- The library's `CLAUDE.md` (Durable and shared topic subscriptions, BL-2165) gives both outcomes: a queue made
  again carrying this subscription's description is declared, bound and consumed; one carrying another description
  makes the declare fail and the attach is refused `amqp:resource-locked`, the queue staying. A second refused bind is
  `amqp:unauthorized-access`. Each needs the queue deleted and made again between the container's declare and its
  bind, as the existing BL-2165 tests in `Surl.Extended.Protocol.Amqp1.UnitTests` arrange it.

## Acceptance criteria

- [x] A named test shows the second declare succeeding and the second bind's answer returned (the attach answered
      and the link consuming).
- [x] A named test shows the second declare refused (the queue made again with its description and other flags) and
      the attach refused `amqp:not-found` with the queue still there.
- [x] `BindQueueDeclaringOnceMoreIfRefused` line 143 is at 2 of 2, and the library shows 100 / 100 with no method
      past complexity 10 and no new `[ExcludeFromCodeCoverage]`.
- [x] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit for `test-writer`. Whichever of the two tests already exists, keep it and add the other.

- 2026-12-05: Gap was the second declare refused. Another description is refused by the first bind (QueueDescriptionDiffers, BL-2299), so the second declare is refused only for other flags: the answer is amqp:not-found (CLAUDE.md), not resource-locked. Added ServeAsync_SubscriptionQueueMadeAgainWithItsDescriptionAndOtherFlagsBetweenTheDeclareAndTheBind_IsRefusedNotFoundAndStays. The second criterion's resource-locked wording stays unticked: the existing ReplacedWithAnotherDescription tests show resource-locked, but through the first bind. Measured 100 / 100, 0 failing.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Blocked. Coverage 100/100 reached, but criterion 2 (second declare refused gives amqp:resource-locked) is unreachable: another description is refused at the first bind, and a refused second declare is amqp:not-found (other flags). Stewart or a planner must fix the criterion's wording.
- 2026-12-05: Coordinator, as the task's planner, corrected criterion 2. It read "the queue made again with another description ... refused `amqp:resource-locked`", which the coverage audit wrote and the code cannot do. Another description is refused at the first bind (`QueueDescriptionDiffers`, `Amqp1ContainerConnection.Subscriptions.cs:257`; library `CLAUDE.md` line 298), so a refused second declare is only the other-flags case, answered `amqp:not-found`. `ServeAsync_SubscriptionQueueMadeAgainWithItsDescriptionAndOtherFlagsBetweenTheDeclareAndTheBind_IsRefusedNotFoundAndStays` shows it; ticked.
- 2026-12-05: Blocked -> Doing. Criterion 2 corrected by the planner
- 2026-12-05: Doing -> Done. All criteria met
