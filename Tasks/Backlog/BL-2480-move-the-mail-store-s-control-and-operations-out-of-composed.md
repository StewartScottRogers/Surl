---
id: BL-2480
title: Move the mail store's control and operations out of ComposedStores into its own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2470, BL-2478]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed:
---
# BL-2480 — Move the mail store's control and operations out of ComposedStores into its own registration

## Goal

The mail store is its own `ISurlStore` registration class holding its reset, snapshot, restore, its declared
relationship to the accounts (BL-2470) and its seed, read and list operations described as data. `ComposedStores`'
mail members remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0131, ADR-0164, ADR-0053 Amendment 1. In `ComposedStores.cs`: the inline
`StoreKind.Mail` registration, `TakeMailSnapshotAsync`, `SeedMailAsync`, `ListMailboxes`, `ListMessages`,
`ReadMessage`, `Summarize` and `MailDeliveredToEnabled`. Move them to a new `MailStoreRegistration.cs` with the
operation names ADR-0200 gives (for example `deliver`, `list_mailboxes`, `list_messages`, `read_message`). The typed
members keep their signatures and forward. Seeding still saves the mail store, so a store on disk holds the message.

## Acceptance criteria

- [ ] `MailStoreRegistration` exists, and `ComposedStores` keeps only one-line forwards for the mail members listed above.
- [ ] Every existing mail test in `Surl.Composition.UnitTests`, `ComposedStoresMailAgreementTests` included, passes unchanged.
- [ ] A test runs each mail operation through BL-2478's generic call and shows the same result, `Seeded` events and refusals (an unknown recipient, an over-quota mailbox) as the typed member.
- [ ] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [ ] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: send over SMTP and read over IMAP keeps working on one store, unchanged.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `deliver`, `list_mailboxes`, `list_messages`, `read_message`; arguments are the typed member's parameters in snake_case.
