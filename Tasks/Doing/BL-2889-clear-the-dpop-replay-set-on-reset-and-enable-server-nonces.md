---
id: BL-2889
title: Clear the DPoP replay set on reset and enable server nonces for --dpop-required
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2741]
touches: [Application/Surl.Composition.UnitLibrary/DpopComposition.cs]
requirement: none
created: 2026-12-12
completed:
---
# BL-2889 — Clear the DPoP replay set on reset and enable server nonces for --dpop-required

## Goal

A test's reset forgets every remembered DPoP `jti`, and a server nonce can be turned on.

## Context

Found by BL-2743. `DpopReplaySet.Clear()` exists ("a test's reset") but nothing calls it, so a reset leaves remembered proofs. `DpopComposition.Compose` passes no `DpopNonceSource`, so `--dpop-required` never answers `use_dpop_nonce`, though `DpopAuthenticationSession` supports it. The `auth` topic's prose says surl sends no nonce and that remembered `jti` values live in memory; update it with this task.

## Acceptance criteria

- [ ] A reset (control endpoint and `Surl.Api`) calls `DpopReplaySet.Clear()`, tested.
- [ ] A way to turn nonces on is added, with its `--aihelp` facts, and `use_dpop_nonce` is tested end to end.
- [ ] The `auth` and `http` topics' prose says what is now true.

## Notes

## Log

- 2026-12-12: Created.
- 2026-12-12: Backlog -> Doing.
