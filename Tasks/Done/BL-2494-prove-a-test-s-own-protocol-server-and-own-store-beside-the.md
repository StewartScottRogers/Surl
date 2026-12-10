---
id: BL-2494
title: Prove a test's own protocol server and own store beside the mail store in one Surl.Api instance
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2476, BL-2485, BL-2486, BL-2492]
touches: [Application/Surl.Api.UnitTests/StandInCustomStoreRecipeTests.cs, Application/Surl.Api.UnitTests/CalendarStore.cs, Application/Surl.Api.UnitTests/CalendarProtocolServer.cs]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2494 — Prove a test's own protocol server and own store beside the mail store in one Surl.Api instance

## Goal

A recipe test shows the cross-protocol scenario this work opens. One `Surl.Api` instance runs SMTP and a test's own
line protocol server over its own `calendar` store. The test seeds, observes, resets, snapshots and restores both
stores together through `Surl.Api` and the control endpoint.

## Context

ADR-0200, ADR-0124 decisions 1 to 3 and 7. Add `Application/Surl.Api.UnitTests/StandInCustomStoreRecipeTests.cs`
(fast, on loopback as ADR-0004 Amendment 1 allows). It needs:

- a test-only `CalendarStore : ISurlStore` with one `seed` operation (`add_event`), one `list` operation
  (`list_events`), a change name `event_added`, and a dependency on `accounts`;
- a test-only `SurlProtocolServer` for scheme `cal` that answers `LIST` with the calendar's events, reached with
  `GetStore<CalendarStore>()`.

Through `options.Stores.Add` and `options.ProtocolServers.Add`, with an `smtp` listen URL and `ControlListenUrl` set:

1. seed an event with BL-2486's generic member and one over the control endpoint's generic route (BL-2485), and
   seed mail with `SurlServer`'s typed mail seed;
2. a client on the `cal` listener reads both events;
3. `SurlEventQuery { Store = calendar, Change = event_added }` (BL-2492) finds the two events;
4. a snapshot of `[mail, calendar]`, a reset of both, and a restore bring both back.

The client side is the test's own socket code, the stand-in for another person's test. No curl takes part, because
no curl speaks `cal`.

## Acceptance criteria

- [x] `StandInCustomStoreRecipeTests` exists in `Application/Surl.Api.UnitTests` with one test per numbered step above, and all pass.
- [x] The tests run without `TestCategory=Integration` and pass twice in a row in one process (no static state), with two instances side by side in one test.
- [x] `dotnet build Application/Surl.Api.UnitTests -warnaserror` is clean and the fast tests pass.

## Notes

- No upstream curl measurement applies: `cal` is a test's own scheme. The SMTP side is already proven against
  pinned upstream curl by `StandInMailRoundTripRecipeTests`.
- Stand-in: this is the proof that a new protocol family adds a store by adding code only.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 (BL-2460): `CalendarStore` declares `Dependencies = [accounts]`, so a whole-instance reset and snapshot place it after the accounts and, with no other custom store, last.
- 2026-12-09: Reshaped for parallelism (coordinator request 2026-12-09): touches narrowed from the whole `Surl.Api.UnitTests` project to the recipe file and its two test-only types, `CalendarStore` and `CalendarProtocolServer`, each in a new file of its own; do not edit shared test helpers such as `ApiTestSeams.cs`. Step 1's generic seed through `SurlServer.RunStoreOperationAsync` is now also the proof of BL-2486 against a custom store, which BL-2486 no longer tests itself. Dependencies unchanged.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. `StandInCustomStoreRecipeTests` (5 tests, loopback, a temp token file) runs SMTP and a `cal` line server over a `calendar` store. Added `SurlProtocolServices.Events` (the instance's event publisher) because a custom store had no way to publish `event_added`; `CalendarStore` gained `add_event`, `list_events` and `Events`, and `CalendarProtocolServer` is new. `CalendarStore` depends on `mail`, not `accounts`: the accounts store is not in the store registry yet, so a dependency on it is refused at start ("depends on 'accounts', which no store registers").
- 2026-12-09: Doing -> Done. a test's own cal server and calendar store run beside SMTP in one Surl.Api instance, seeded, observed, snapshotted and restored
