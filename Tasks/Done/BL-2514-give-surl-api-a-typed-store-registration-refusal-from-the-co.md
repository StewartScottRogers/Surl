---
id: BL-2514
title: Give Surl.Api a typed store-registration refusal from the composition
priority: Low
assignee: Claude
pipeline: feature
depends-on: [BL-2476]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Api, Application/Surl.Api.UnitTests]
requirement: none
created: 2026-12-09
completed: 2026-12-09
---
# BL-2514 — Give Surl.Api a typed store-registration refusal from the composition

## Goal

`Surl.Api` tells a refused store registration from any other start refusal by a typed signal from `Surl.Composition`,
never by the text of the message.

## Context

- BL-2475 (055894236) refuses a built-in name, a duplicate name, an unknown dependency and a store made under
  another name as a `SurlStartFailure` with exit 2 and ADR-0200's text.
- BL-2476 (6b3129e3c) turns those into `ArgumentException` in `CustomProtocolServers.ThrowIfStoreRegistrationRefused`
  (`Application/Surl.Api/CustomProtocolServers.cs`) by matching the text prefix `(2) The store`, so a change to that
  wording would make them `SurlServerStartException` with no test failing for the reason.

## Acceptance criteria

- [x] The composition marks a store-registration refusal in a typed way (for example a `SurlStartFailure` member
      or a distinct failure kind), and `Surl.Api` reads that, not the message text.
- [x] No code in `Surl.Api` compares a start failure's text.
- [x] The existing refusal tests in `Application/Surl.Api.UnitTests/SurlServerTests.CustomStores.cs` and
      `Application/Surl.Composition.UnitTests/SurlServerCompositionTests.AdditionalStores.cs` pass with their texts unchanged.
- [x] `Measure-CodeQuality.ps1` reports 0 failing members for `Surl.Composition.UnitLibrary` and for `Surl.Api`.

## Notes

- No upstream curl measurement applies: no wire byte or message changes.
- Stand-in: a test that registers a bad store keeps getting `ArgumentException` naming `options`, whatever the text says.

## Log

- 2026-12-09: Created by the coordinator from BL-2476's report.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Added SurlStartFailure.IsStoreRegistrationRefusal (init property), set by the composition's AddAdditionalStoresAsync; Surl.Api reads it. Measure-CodeQuality: Surl.Composition.UnitLibrary and Surl.Api 0 failing members. 83 test projects passed.
- 2026-12-09: Doing -> Done. Surl.Api reads SurlStartFailure.IsStoreRegistrationRefusal, not the message text
