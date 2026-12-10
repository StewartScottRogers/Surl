---
id: BL-2511
title: Keep the mail owner agreement's before set exact across a reset or restore of both mail and accounts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2504, BL-2484]
touches: [Application/Surl.Composition.UnitLibrary/MailOwnerAgreement.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.Accounts.cs, Application/Surl.Composition.UnitLibrary/ComposedStores.cs, Application/Surl.Composition.UnitTests/ComposedStoresMailAgreementTests.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2511 — Keep the mail owner agreement's before set exact across a reset or restore of both mail and accounts

## Goal

After a reset or restore that covers both the mail store and the accounts, the next mail-only or accounts-only reset or restore makes the mail owners agree with the accounts exactly, and `ComposedStores.cs`' doc comments describe the declared agreement as it now runs.

## Context

BL-2470 moved the mail-follows-accounts agreement onto the mail store's declared `StoreAgreement` (ADR-0200, ADR-0195 decision 8). `MailOwnerAgreement` keeps the mail-eligible names from the last agreement as the "before" set for the next one. A reset or restore covering both stores runs no agreement, so when it changes the accounts, that set goes stale.

The stale set matters only when a name's mail eligibility changed in that restore and the name is held but not configured. Making it exact needs a hook on the accounts store's step in `ComposedStores.Accounts.cs`, which BL-2470 could not touch. BL-2504 is moving that step now.

BL-2470 also left out-of-date doc comments in `ComposedStores.cs` (around the old lines 156-157 and 215) that still describe the hard-coded mail/accounts rule.

## Acceptance criteria

- [x] A test resets or restores both `mail` and `accounts` with a changed account set, then resets `accounts` alone, and shows the mail owners agree exactly with the account book, including a held but unconfigured name whose eligibility changed.
- [x] The "before" set is refreshed after any reset or restore step of the accounts store, whether or not an agreement runs.
- [x] `ComposedStoresMailAgreementTests` and `ComposedStoresAgreementTests` still pass unchanged.
- [x] `ComposedStores.cs`' doc comments no longer describe a hard-coded mail/accounts rule.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members, and the whole solution builds with green fast tests.

## Notes

- No upstream curl measurement applies; no protocol byte changes.
- Stand-in: "Controllable": a test that resets accounts alone after a full restore gets the mail view it expects.

## Log

- 2026-12-09: Created.
- 2026-12-09: Filed by the coordinator from BL-2470's report.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. The before set is taken from the book as it is now at the start of every mail and accounts reset or restore step (not after the accounts step, which would erase the before an accounts-alone agreement needs), so it is exact for the next agreement. ComposedStores.cs doc comments updated.
- 2026-12-09: Doing -> Done. Mail owner agreement's before set stays exact across a reset or restore of both stores
