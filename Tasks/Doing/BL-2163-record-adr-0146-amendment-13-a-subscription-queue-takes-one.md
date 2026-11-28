---
id: BL-2163
title: Record ADR-0146 Amendment 13: a subscription queue takes one filter and no unbind
priority: Low
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Planning/Decisions/ADR-0146-how-the-amqp-1-0-container-serves-transactions-durable-subscriptions-and-source-filters.md]
requirement: none
created: 2026-11-28
completed:
---
# BL-2163 — Record ADR-0146 Amendment 13: a subscription queue takes one filter and no unbind

## Goal

ADR-0146 records, as Amendment 13, the rule that a bus queue carrying a subscription description takes one
filter, only from a connection that declared it naming its description, and no unbind.

## Context

- Split from BL-2011 (timed out at the run's time limit). The rule is the one BL-2011's Notes worked out;
  BL-2164 builds it in `Surl.MessageBus.UnitLibrary` and BL-2165 makes the AMQP 1.0 container redeclare
  when its first bind is refused.
- BL-2011's run wrote the whole amendment, and the edits pointing Amendments 2, 5, 6 and 8 at it instead
  of at BL-2011, in the stash "darkfactory BL-2011 20261128-060304". Find its index N with
  `git stash list` (match the message), then take the file with
  `git diff "stash@{N}^" "stash@{N}" -- Documentation/Planning/Decisions/ADR-0146-how-the-amqp-1-0-container-serves-transactions-durable-subscriptions-and-source-filters.md | git apply`.
  If the ADR gained a later amendment since, renumber to the next free number and fix the anchor link
  in Amendment 2.
- Read it against the code as it is now: Amendment 13 states intent for BL-2164 and BL-2165; check each
  item says what those tasks will build (items 2 and 4 name the container's redeclare and the 403).

## Acceptance criteria

- [ ] ADR-0146 has Amendment 13 (or the next free number), marked "Decided by Claude under Stewart's delegation", stating the one-filter, declarer-only first bind and no-unbind rules, with its alternatives considered.
- [ ] No sentence in ADR-0146 still says keeping other clients' bindings off a described queue is BL-2011 or open; Amendments 2, 5, 6 and 8 point at the new amendment instead.

## Notes

## Log

- 2026-11-28: Created.
- 2026-11-28: Backlog -> Doing.
