---
id: BL-2823
title: Add the dpop store, DpopEvent and its reach through the hosts
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2740]
touches: [Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2823 — Add the dpop store, DpopEvent and its reach through the hosts

## Goal

The `dpop` store, `DpopEvent` and their reach through `Surl.Api`, `Surl.Mcp` and the control endpoint exist, so a test sees why each DPoP proof was judged and can read, replay and rotate.

## Context

ADR-0223 decision 7 (stand-in contract) and decision 10. ADR-0200 (a store keyed by name), ADR-0171 (a new event kind reaches the hosts), ADR-0182. BL-2740 publishes the exchange and `LoginJudgedEvent` only; this task adds the record to `Surl.Protocol.Abstractions` and the publishing in the HTTP server. BL-2742 depends on it.

## Acceptance criteria

- [x] The `dpop` store has `read_state`, `list_proofs` (SHA-256 hex of each `jti`, expiry, thumbprint, oldest first), `forget_proof`, `rotate_nonce` and `clear`, and none returns a nonce, a proof or a token (tests).
- [x] Reset empties the replay set, drops current nonces and restarts each nonce stream; snapshot and restore bring set, nonces and stream positions back (tests).
- [x] `DpopEvent(long? ExchangeId, string Action, string Path, string Thumbprint, string Reason)` is published for `ProofAccepted`, `ProofRefused` (ADR-0223 decision 3 reason names), `TokenRefused`, `NonceIssued` and `TokenBound`, and holds no proof, token, nonce, `jti` or signature (tests).
- [x] A change to the replay set publishes one `StoreChangedEvent` (`dpop/proofs/<n>`).
- [x] The event reaches `Surl.Api`, `Surl.Mcp` and the control endpoint as ADR-0171 requires, and its completeness tests pass.

## Notes

- Store: `DpopStore` (Surl.Composition) behind `DpopComposition.ComposeStore`; operations `read_state`, `list_proofs`, `forget_proof` (argument `jti_hash`), `rotate_nonce`, `clear`. Snapshot keeps replay entries, current nonces, issued count and stream positions (`DpopNonceSource.Capture/Restore`, `IDpopRandom.Positions/Restore`).
- `DpopEvent.Action` is a string whose values are snake_case constants (`proof_accepted`, `proof_refused`, `token_refused`, `nonce_issued`, `token_bound`); the control JSON gained a `thumbprint` member. Published by `DpopAuthenticationSession`; `Written` `proofs/<n>` published there too, `Deleted` by `forget_proof`.
- `TokenBound` is defined and tested at the event level, but the provider that binds tokens is BL-2822, and `token-expired` cannot be told from `token-unknown` by the inner session; both publishings are filed as BL-2896.
- Touched beyond the listed touches: Surl.Composition, Surl.Api, Surl.Mcp.UnitLibrary, Surl.Control.UnitLibrary, Surl.Dpop.
- Measured (Measure-CodeQuality.ps1): Surl.Dpop 100/100, Surl.Protocol.Abstractions 100/100, Surl.Control 100/100, Surl.Protocol.Http 100/100, Surl.Composition 100/100, Surl.Mcp.UnitLibrary 100/100, Surl.Api 100/100 (line/branch); no failing member.

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. the dpop store has read_state, list_proofs, forget_proof, rotate_nonce and clear, keeps set and nonces in a snapshot, and DpopEvent reaches Surl.Api, Surl.Mcp and the control endpoint
