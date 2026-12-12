---
id: BL-2810
title: Add the privacy-pass store, PrivacyPassEvent and mint_token
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2749]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Protocols/Http/Surl.Protocol.Http.UnitLibrary, Protocols/Http/Surl.Protocol.Http.UnitTests, Foundation/Surl.Protocol.Abstractions.UnitLibrary, Foundation/Surl.Protocol.Abstractions.UnitTests]
requirement: none
created: 2026-12-11
completed: 2026-12-12
---
# BL-2810 — Add the privacy-pass store, PrivacyPassEvent and mint_token

## Goal

The Privacy Pass issuer and origin publish `PrivacyPassEvent` on the instance event stream, and a `privacy-pass` store holds the spent set and offers `read_key`, `list_spent`, `forget_spent`, `mint_token` and `clear`.

## Context

Source: `Z:\repos\Surly\Documentation\Bug-Reports\Completed\2026-12-10T2320-Surl-bug-report.md`, item 18. Designed by ADR-0224 (BL-2745), decisions 6 and 9. Oracle: specification (ADR-0210). BL-2749 built the spent set as a plain class with its 100,000 cap; this task wraps it as the in-memory store (ADR-0200), publishes the event kind of ADR-0224 decision 6 item 2 (follow ADR-0171 so it reaches `Surl.Api`, `Surl.Mcp` and the control endpoint) and one `StoreChangedEvent` per spent-set change. `mint_token` signs with the issuer key directly (no exchange), with a nonce from `IPrivacyPassRandom`.

## Acceptance criteria

- [x] `PrivacyPassEvent` (`ChallengeSent`, `TokenIssued`, `IssuanceRefused`, `TokenAccepted`, `TokenRefused` with ADR-0224's reasons) is published once per case, with the exchange id, the path and the key ID, and holds no nonce, token, signature or private key (tests).
- [x] The `privacy-pass` store's five operations work as ADR-0224 decision 6 says: `mint_token` returns an `Authorization` value the origin accepts once; `forget_spent` lets it be spent again; reset empties the spent set, snapshot and restore keep it, none touches the key (tests).
- [x] The event reaches `Surl.Api`, `Surl.Mcp` and the control endpoint as ADR-0171 requires (tests).
- [x] `dotnet build -warnaserror` is clean, the fast tests pass, and the touched libraries stay at 100% line and branch coverage.

## Notes

From BL-2889: `PrivacyPassSpentTokens` is not cleared by any reset today; the `privacy-pass` store's reset must call `Clear()` (follow `DpopComposition.ComposeStore`, joined through a `ControlledPrivacyPass` helper so `ComposeStores` stays under complexity 10).

## Log

- 2026-12-11: Created.
- 2026-12-12: Backlog -> Doing.
- 2026-12-12: Doing -> Done. privacy_pass store and PrivacyPassEvent built; coverage 100/100 on all touched libraries
