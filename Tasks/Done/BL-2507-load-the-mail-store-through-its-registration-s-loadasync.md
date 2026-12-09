---
id: BL-2507
title: Load the mail store through its registration's LoadAsync
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2480, BL-2500]
touches: [Application/Surl.Composition.UnitLibrary/MailStoreRegistration.cs, Application/Surl.Composition.UnitTests/MailStoreLoadTests.cs]
requirement: FR-058
created: 2026-12-09
completed: 2026-12-09
---
# BL-2507 — Load the mail store through its registration's LoadAsync

## Goal

`MailStoreRegistration.LoadAsync` loads the mail store from `<data directory>/.surl/mail` through an
`IStoreFolder`, with the same contents, failure texts and exit codes as `SurlServerComposition.LoadMailStoreAsync`.

## Context

Part of BL-2472's split (coordinator request 2026-12-09). ADR-0200 decision 2 (folder name `mail`), ADR-0050
decision 7, ADR-0100 decision 2.3, ADR-0102 decisions 1 and 5. Today's loader is `LoadMailStoreAsync` over
`ComposeMailStoreFiles` in `Application/Surl.Composition.UnitLibrary/SurlServerComposition.cs`, given the account
names, the `MailDomainConfiguration` and the `TimeProvider`; read and call it or its helpers, do not edit that file.
`MailStoreRegistration` is BL-2480's; the folder is BL-2500's `ContentFileSystemStoreFolder`.

`LoadAsync` builds the `MailboxStore` from the folder; a registration built over an existing `MailboxStore` (as
`ComposedStores` builds it today) keeps working. The start still calls the old loader: BL-2473 switches it. A
malformed file throws `StoreLoadException` whose `Reason` is exactly the old `(37)` text's reason. A route the mail
store refuses (`MailRouteException`, described by `MailboxComposition.DescribeRouteFailure`) is an option mistake,
exit 2, not a file failure: keep that text and exit code distinguishable for BL-2473, as `ComposeUnderTheLockAsync`
tells them apart today.

## Acceptance criteria

- [x] A test over an in-memory `IContentFileSystem` holding a `.surl/mail` tree shows `LoadAsync` reads the files the old loader reads and yields mailboxes and messages equal to the old loader's.
- [x] A test with a malformed mail index shows `StoreLoadException` with the old loader's `<file>` and `<reason>`.
- [x] A test with a mail route the store refuses shows the old `(2)` text, told apart from a file failure.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean, fast tests pass, and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: on-disk formats and messages are unchanged.
- Stand-in: send over SMTP and read over IMAP still share one store loaded once.
- `touches` is narrowed to two files so the five loads run side by side. Add tests only in the new file; do not
  edit shared test helpers or `Application/Surl.Composition.UnitLibrary/CLAUDE.md` (BL-2495 brings it up to date).

## Log

- 2026-12-09: Created.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. MailStoreRegistration.LoadAsync loads the mail store from the .surl/mail IStoreFolder as the old loader does; route refusals stay MailRouteException (exit 2) apart from StoreLoadException (37)
