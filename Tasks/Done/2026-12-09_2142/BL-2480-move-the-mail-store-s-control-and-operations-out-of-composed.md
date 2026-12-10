---
id: BL-2480
title: Move the mail store's control and operations out of ComposedStores into its own registration
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2470, BL-2478]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.Mail.cs, Application/Surl.Composition.UnitLibrary/MailStoreRegistration.cs, Application/Surl.Composition.UnitTests/MailStoreOperationsTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2480 — Move the mail store's control and operations out of ComposedStores into its own registration

## Goal

The mail store is its own `ISurlStore` registration class holding its reset, snapshot, restore, its declared
relationship to the accounts (BL-2470) and its seed, read and list operations described as data. `ComposedStores`'
mail members remain only as one-line forwards.

## Context

ADR-0200 decisions 2 and 5, ADR-0131, ADR-0164, ADR-0053 Amendment 1. In `ComposedStores.Mail.cs` (BL-2498 put
them there; BL-2470 moved the agreement into `MailRegistration()`): `MailRegistration()`, `TakeMailSnapshotAsync`, `SeedMailAsync`, `ListMailboxes`, `ListMessages`,
`ReadMessage`, `Summarize` and `MailDeliveredToEnabled`. Move them to a new `MailStoreRegistration.cs` with the
operation names ADR-0200 gives (for example `deliver`, `list_mailboxes`, `list_messages`, `read_message`). The typed
members keep their signatures and forward. Seeding still saves the mail store, so a store on disk holds the message.

## Acceptance criteria

- [x] `MailStoreRegistration` exists, holding the mail store's `StoreAgreement` with the accounts, and every member in `ComposedStores.Mail.cs` is a one-line forward (`MailRegistration()` returns the `MailStoreRegistration`).
- [x] Every existing mail test in `Surl.Composition.UnitTests`, `ComposedStoresMailAgreementTests` included, passes unchanged.
- [x] A test runs each mail operation through BL-2478's generic call and shows the same result, `Seeded` events and refusals (an unknown recipient, an over-quota mailbox) as the typed member.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: send over SMTP and read over IMAP keeps working on one store, unchanged.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 5 (BL-2460): operation names `deliver`, `list_mailboxes`, `list_messages`, `read_message`; arguments are the typed member's parameters in snake_case.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two Composition projects to `ComposedStores.Mail.cs` (BL-2498's partial file), the new `MailStoreRegistration.cs` and the new test file `MailStoreOperationsTests.cs` (put the generic-call tests there), so it runs beside the other store moves. The dependency on BL-2470 stays: it moves the `MailRegistration()` that BL-2470 changes. Do not edit `ComposedStores.cs` or `MailOwnerAgreement.cs`; leave `Application/Surl.Composition.UnitLibrary/CLAUDE.md` to BL-2495. Loading the mail store through this class is BL-2507's.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. The mail store is its own MailStoreRegistration with deliver, list_mailboxes, list_messages and read_message operations; ComposedStores.Mail.cs only forwards.
