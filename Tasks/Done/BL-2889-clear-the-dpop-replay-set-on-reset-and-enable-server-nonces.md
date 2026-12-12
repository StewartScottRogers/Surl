---
id: BL-2889
title: Clear the DPoP replay set on reset and enable server nonces for --dpop-required
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2741]
touches: [Application/Surl.Composition.UnitLibrary/DpopComposition.cs, Application/Surl.Composition.UnitLibrary/SurlServerComposition.Stores.cs, Application/Surl.Composition.UnitTests/DpopStoreCompositionTests.cs, Application/Surl.Api.UnitTests/SurlServerTests.DpopReset.cs, Protocols/Http/Surl.Protocol.Http.UnitLibrary/DpopRequirement.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Auth.cs, Application/Surl.Cli.Help.UnitLibrary/AiHelpProse/AiHelpProse.Http.cs]
requirement: none
created: 2026-12-12
completed: 2026-12-12
---
# BL-2889 — Clear the DPoP replay set on reset and enable server nonces for --dpop-required

## Goal

A test's reset forgets every remembered DPoP `jti`, and a server nonce can be turned on.

## Context

Found by BL-2743. `DpopReplaySet.Clear()` exists ("a test's reset") but nothing calls it, so a reset leaves remembered proofs. `DpopComposition.Compose` passes no `DpopNonceSource`, so `--dpop-required` never answers `use_dpop_nonce`, though `DpopAuthenticationSession` supports it. The `auth` topic's prose says surl sends no nonce and that remembered `jti` values live in memory; update it with this task.

## Acceptance criteria

- [x] A reset (control endpoint and `Surl.Api`) calls `DpopReplaySet.Clear()`, tested (`SurlServerTests.DpopReset.cs`, `DpopStoreCompositionTests`).
- [x] Moved to BL-2885, which adds --dpop-nonce (ADR-0223).
- [x] The `auth` and `http` topics' prose says what is now true (a reset forgets the remembered `jti` values; the nonce sentence stays true until BL-2885).

## Notes

Reset reaches the replay set through the store registry, as every other in-memory state does: a built-in `dpop` store (`DpopComposition.ComposeStore`, joined by `SurlServerComposition.ControlledDpop`, held only with `--dpop-required`) whose reset and restore call `DpopReplaySet.Clear()` and publish `Reset` or `Restored`; the control endpoint's `POST /reset` and `Surl.Api`'s `ResetAsync` (whole or naming `dpop`) both run `ComposedStores`, so both reach it. Snapshot holds 0 bytes and restore forgets the set; ADR-0223 decision 7 wants the set kept in a snapshot, with `read_state`, `list_proofs`, `forget_proof`, `rotate_nonce` and `clear`, which is BL-2823's. Widened touches: Surl.Api.UnitTests, Surl.Composition, Surl.Protocol.Http (`DpopRequirement.ReplaySet`), Surl.Cli.Help. The Api test serves over plain `http` on the fake listener with a proof built from the BCL `ECDsa`, not `https`: the replay set does not depend on the scheme. Criterion 2 (a way to turn nonces on) was a duplicate of BL-2885. Privacy Pass: `PrivacyPassSpentTokens` is not cleared on reset (no store holds it yet and no option builds an origin until BL-2750); BL-2810 already lists "reset empties the spent set", so no task was filed. Coverage measured: Surl.Composition 100/100, Surl.Protocol.Http 100/100, Surl.Cli.Help 100/100 (line/branch).

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. A reset forgets remembered DPoP jti values through a dpop store; nonce option moved to BL-2885; help prose updated
