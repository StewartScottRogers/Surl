---
id: BL-2411
title: Name the renamed test in the Amqp1 matrix row Amqp1:Surl-Subscriptions-3
priority: Normal
assignee: Claude
pipeline: docs
depends-on: []
touches: [Documentation/Conformance/Extended/Amqp1.md]
requirement: FR-079
created: 2026-12-05
completed: 2026-12-05
---
# BL-2411 — Name the renamed test in the Amqp1 matrix row Amqp1:Surl-Subscriptions-3

## Goal

Every test named in the Amqp1 matrix's "Covered by" cells exists.

## Context

Found by the 2026-12-05 align-and-document audit, which resolved every `Class.Method` and
bare method name in the 20 matrices under `Documentation/Conformance/Extended/` against the
`.UnitTests` sources. This is the only name that does not exist.

`Documentation/Conformance/Extended/Amqp1.md:186` (row `Amqp1:Surl-Subscriptions-3`) names
`ServeAsync_SubscriptionAnotherClientBoundFurther_IsRefusedUnauthorizedAndNothingIsSent`.
No such method exists. Commit 1a3d565af (BL-2164, 2026-11-28) renamed it; the test now is
`ServeAsync_SubscriptionAnotherClientTriesToRebind_RefusesTheBindAndUnbindAndResumes` in
`Protocols/Messaging/Surl.Extended.Protocol.Amqp1.UnitTests/
Amqp1ContainerConnectionTests.Subscriptions.cs:743`. It asserts that another client's bind
and unbind are `AccessDenied`, no `Detach` is written, and the subscription resumes with
its message. Read it, then correct the cell and the row text if the test no longer proves
what the row says about an already-bound subscription "stays unchanged when refused".

## Acceptance criteria

- [x] The cell names a test method that exists in `Amqp1ContainerConnectionTests*.cs`.
- [x] Every other test named in that row still exists, and the row's sentence is true of
      what the named tests assert.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. Row names ServeAsync_SubscriptionAnotherClientTriesToRebind_RefusesTheBindAndUnbindAndResumes and says what it asserts
