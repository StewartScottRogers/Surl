---
id: BL-2470
title: Declare the mail store's dependency on the accounts and run the owner agreement from it
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2469]
touches: [Application/Surl.Composition.UnitLibrary/ComposedStores.ChosenStores.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Mail.cs, Application/Surl.Composition.UnitLibrary/MailOwnerAgreement.cs, Application/Surl.Composition.UnitTests/ComposedStoresAgreementTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2470 — Declare the mail store's dependency on the accounts and run the owner agreement from it

## Goal

The rule "mail follows the accounts" (ADR-0195 decision 4) runs because the mail store declares its relationship to
the accounts, not because `ComposedStores` checks for mail and accounts by name.

## Context

ADR-0200 decision 3, ADR-0195 decision 4, ADR-0185. Today `ComposedStores.ChosenStores.cs` and `ComposedStores.cs`
check whether exactly one of `StoreKind.Mail` and `StoreKind.Accounts` was reset or restored, then call
`MailOwnerAgreement` (`MailOwnerAgreement.cs`). Replace those checks with the declared relationship ADR-0200
defines, for example a follow-up the dependent store declares on the store it depends on. `ComposedStores` then
runs every declared follow-up generically, and no line of `ComposedStores*.cs` names mail or accounts for this
rule.

Behaviour is unchanged: with exactly one of the two named alone, in a set, or held alone by a snapshot, the
agreement runs. With both or neither nothing extra happens. A failure is a `ComposedStoreException` naming the mail
store, and `StoreChange.Created` is published for a mailbox the agreement makes.

## Acceptance criteria

- [x] `ComposedStoresMailAgreementTests` passes unchanged.
- [x] `grep -nE "StoreKind\.(Mail|Accounts)|StoreName.*(mail|accounts)" Application/Surl.Composition.UnitLibrary/ComposedStores*.cs` finds no condition for the agreement. The relationship is declared on the mail store's registration.
- [x] A new test with two test-only `ISurlStore`s, one declaring a follow-up on the other, shows the follow-up runs after a reset of exactly one of them and not after a reset of both.
- [x] `dotnet build Application/Surl.Composition.UnitLibrary -warnaserror` is clean.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for the library, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies.
- Stand-in: a custom store, such as a calendar that follows the accounts, declares the same kind of relationship
  without a central edit.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decision 3 (BL-2460): the declared relationship is `StoreAgreement(accounts, MailOwnerAgreement over the mail store and the accounts)` on the mail registration, run once after the last store of a reset or restore that covered exactly one of the two.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the two Composition projects to the files it edits. After BL-2498 and BL-2469 the mail registration and its `StoreAgreement` are built by `MailRegistration()` in `ComposedStores.Mail.cs`; the checks to replace are in `ComposedStores.ChosenStores.cs` (`HoldsExactlyOneOfMailAndAccounts`, `RunStoreStepAsync`). Today `RunStoreStepAsync` reads whether the owners were mail-eligible before the step; carry that inside the agreement (`MailOwnerAgreement.cs`), not in `ComposedStores`. The new test with two test-only stores goes in `ComposedStoresAgreementTests.cs`; `ComposedStoresMailAgreementTests.cs` is not edited. Leave `ComposedStores.cs` and `Application/Surl.Composition.UnitLibrary/CLAUDE.md` alone (BL-2495 updates the latter). Runs beside BL-2478; BL-2480 waits on it because it moves `MailRegistration()` with the agreement.
- 2026-12-09: Coordinator note from BL-2469: the mail registration already declares StoreAgreement(accounts, ...), but ComposedStores does not run it yet; the hard-coded rule still does. Its delegate reads the mail-eligible set at agree time, because the 'before' set is not available to a bare delegate. This task must supply that set when it runs the agreement from the declaration.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Doing -> Done. Mail follows accounts runs from the mail store's declared StoreAgreement; ComposedStores runs every declared agreement generically
