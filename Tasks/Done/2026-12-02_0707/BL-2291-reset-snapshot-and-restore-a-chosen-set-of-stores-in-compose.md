---
id: BL-2291
title: Reset, snapshot and restore a chosen set of stores in ComposedStores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2076]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-11-29
completed: 2026-11-29
---
# BL-2291 — Reset, snapshot and restore a chosen set of stores in ComposedStores

## Goal

`ComposedStores` resets, snapshots and restores a named set of stores, and a reset or restore of exactly one of the
mail store and the accounts leaves the two agreeing.

## Context

ADR-0195 (decisions 2, 3, 4, 5 and 8) is the specification. Today `ComposedStores`
(`Application/Surl.Composition.UnitLibrary/ComposedStores.cs`) acts on every store or on one `StoreKind`, and
`RestoreAsync` puts back everything its snapshot holds. A one-store accounts or mail reset leaves the mail store's
reached owners out of step with the account book (`AddAccount` and `RemoveAccount` are the only callers of
`MailboxStore.AddOwner` and `RetireOwner`, ADR-0185).

Add, in a new partial file if that keeps `ComposedStores.cs` readable:

- `ResetAsync(IReadOnlyCollection<StoreKind>, CancellationToken)`,
  `TakeSnapshotAsync(IReadOnlyCollection<StoreKind>, CancellationToken)` and
  `RestoreAsync(ComposedSnapshot, IReadOnlyCollection<StoreKind>, CancellationToken)`, with ADR-0195 decision 8's
  exceptions and decision 2's two refusal texts, checked before anything changes. The private
  `TakeSnapshotAsync(IReadOnlyList<ComposedStoreRegistration>, ...)` needs another name to avoid an ambiguous call.
- Decision 4: the configured and ever-held account name sets (guard them with a lock; hosts add accounts
  concurrently) and the three rules, run immediately after the one store's step, a failure named as the `Mail`
  store's. It applies to the single-`StoreKind` overloads and to a restore of a snapshot holding only one of the two.
- The single-`StoreKind` overloads keep their signatures and still throw `ArgumentOutOfRangeException` for a store
  not held. The whole-instance members behave exactly as today.

Make the XML docs of `ComposedStores` and `ComposedServing.Stores` and the project's `CLAUDE.md` true: until
BL-2292 to BL-2287 land, the three hosts act on every store together, which the class summary's "all drive
this surface" does not say today.

Stand-in: this is the seam by which a test resets or restores one store, the in-memory ones also with `--directory`.
Each named store publishes its usual `Reset` or `Restored` event; a mailbox made by decision 4 publishes `Created`.
No new store, seed or fault.

## Acceptance criteria

- [x] Tests in `Surl.Composition.UnitTests` show a set reset, snapshot and restore changing and publishing only the named stores, in `RegisteredStoreOrder` however named, a repeated name counting once.
- [x] Tests show an empty set (`ArgumentException`), a store not held and a store not in the snapshot (`ComposedStoreException` with ADR-0195's text) each changing nothing.
- [x] A test on a data directory resets, snapshots and restores `Accounts` and `Sessions`, and a set naming `Content` is refused naming `Content`.
- [x] Tests show decision 4 for an accounts-only reset and restore and a mail-only reset and restore: a run-time account, and a configured account removed at run time, have the mail view the ADR states; naming both, or the whole instance, behaves as before.
- [x] `dotnet build` is clean and the fast tests pass with the library at 100% line and branch coverage.

## Notes

- Plan: ADR-0195 is the plan. The set members and the one step every reset and restore runs a store through are in
  `ComposedStores.ChosenStores.cs`; decision 4 is the internal `MailOwnerAgreement`. Tests:
  `ComposedStoresChosenStoresTests` (criteria 1 to 3), `ComposedStoresMailAgreementTests` (criterion 4).
- Choice: `AddAccount` and `RemoveAccount` moved into `MailOwnerAgreement` and run under the same lock as the
  agreement. ADR-0195 asks only for the name sets to be guarded; review showed a host adding or removing an account
  during the agreement could otherwise leave a removed account with a mail view, or a held one without.
- Choice: the agreement passes over the name `:shared` (the shared folders' owner) as it does the empty name.
  `AddOwner` throws `ArgumentException` for it, and it never owns an account's mail.
- Choice: for a snapshot restore, a not-held store is judged before a store not in the snapshot, and the latter also
  names the first in `StoreKind` declaration order (decision 2 gives that order for the former only).
- Choice: no `SaveChangesAsync` after the agreement, as `AddAccount` does none. On a `--directory` store the
  agreement only reaches or retires owners it already holds, since a mail reset or restore refuses there.
- No upstream curl measurement: no byte a protocol server sends changes (ADR-0195, "Context").
- Verified: build with 0 warnings, format check clean, fast tests green in 83 test assemblies
  (`Surl.Composition.UnitTests` 1010 passed); `Measure-CodeQuality.ps1`: `Surl.Composition.UnitLibrary` 100% line,
  100% branch, 0 failing members, worst CRAP 10.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-11-29: Doing -> Done. ComposedStores resets, snapshots and restores a chosen set of stores, and one of mail or accounts alone leaves the two agreeing
