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
completed:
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

- [ ] A named test shows the second declare succeeding and the second bind's answer returned (the attach answered
      and the link consuming).
- [ ] A named test shows the second declare refused (the queue made again with another description) and the attach
      refused `amqp:resource-locked` with the queue still there.
- [ ] `BindQueueDeclaringOnceMoreIfRefused` line 143 is at 2 of 2, and the library shows 100 / 100 with no method
      past complexity 10 and no new `[ExcludeFromCodeCoverage]`.
- [ ] `dotnet build` is clean and `dotnet test --filter "TestCategory!=Integration"` is green.

## Notes

- Filed by the coverage audit for `test-writer`. Whichever of the two tests already exists, keep it and add the other.

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
