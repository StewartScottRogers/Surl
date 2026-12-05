---
id: BL-2404
title: Pin the SMTP alias delivery events and the alias over-quota refusal in SmtpDeliveredToTests
priority: Low
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Mail/Surl.Protocol.Smtp.UnitTests]
requirement: none
created: 2026-12-05
completed: 2026-12-05
---
# BL-2404 — Pin the SMTP alias delivery events and the alias over-quota refusal in SmtpDeliveredToTests

## Goal

`SmtpDeliveredToTests` pins, for partly overlapping aliases, that each owner's delivery event names only that owner's
addresses with `--mail-delivered-to` on and off, and that one over-quota owner behind an alias stores nothing for any
owner.

## Context

Test-only. BL-2000 (Done 2026-11-27) already gives each owner only the envelope addresses that reached it and sets
`StoreChangedEvent.DeliveredFor` whatever the option; ADR-0053 Amendment 1 decisions 3, 4 and 7
(`Documentation/Planning/Decisions/`) say why. Deferred BL-1995 and BL-1996 asked for these two cases, and checking
on 2026-12-05 found no test that covers them:

- `ServeAsync_RecipientThenAliasReachingAnotherOwner_EachDeliveredEventNamesOnlyItsOwnersPaths` covers events only
  for a recipient followed by an alias, not for two partly overlapping aliases.
- `ServeAsync_OneOwnerOverQuota_StoresNothingForAnyOwner` uses two separate recipients (`Ann`, `Bob`), not one
  alias that names both.

Work in `Protocols/Mail/Surl.Protocol.Smtp.UnitTests/SmtpDeliveredToTests.cs` and reuse its helpers (`DomainStore`,
`Session`, `ServeAsync`, `Inbox`, `RepliesAfterHello`, `RecordingSurlEventPublisher`) and its aliases: `team@example.com`
is ann and bob, `pair@example.com` is bob and cat. If `DomainStore` takes no events publisher or quota alongside the
aliases, extend the test helper, not production code. If a new test fails, production disagrees with ADR-0053: stop,
leave the test failing out of the commit, and file a task naming the failure.

## Acceptance criteria

- [x] A new `[DataRow(true)]`/`[DataRow(false)]` test, `ServeAsync_PartlyOverlappingAliases_EachDeliveredEventNamesOnlyItsOwnersAddresses`, sends `RCPT team@example.com` then `pair@example.com` and asserts each owner's `StoreChangedEvent.DeliveredFor`, in `RCPT` order: ann `team@example.com`; bob `team@example.com`, `pair@example.com`; cat `pair@example.com`.
- [x] A new `ServeAsync_OneAliasOwnerOverQuota_StoresNothingForAnyOwner` sends `RCPT team@example.com` with ann over quota, finds `452 4.2.2 Mailbox full` in the replies, and finds ann's and bob's inboxes empty.
- [x] Only files under `Protocols/Mail/Surl.Protocol.Smtp.UnitTests` change; every existing test passes with its expected values unchanged.
- [x] `dotnet build -warnaserror` is clean and the fast tests (`dotnet test --filter "TestCategory!=Integration"`) are green.

## Notes

## Log

- 2026-12-05: Created.
- 2026-12-05: Backlog -> Doing.
- 2026-12-05: Doing -> Done. SmtpDeliveredToTests now pins partly overlapping alias delivery events and the alias over-quota refusal
