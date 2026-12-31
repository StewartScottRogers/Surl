---
id: BL-3009
title: Name the exchange in every event a request causes, not only store changes
priority: Normal
assignee: Claude
pipeline: direct
depends-on: []
touches: [Protocols/Http/Surl.OpenIdProvider.UnitLibrary, Protocols/Http/Surl.OpenIdProvider.UnitTests]
requirement: none
created: 2026-12-24
completed: 2026-12-24
---
# BL-3009 — Name the exchange in every event a request causes, not only store changes

## Goal

Every event on the stream that a client's request causes carries the ID of its exchange.

## Context

Found by BL-3006 on 2026-12-24: the DPoP "token bound" event (`OAuth2DpopBinding.PublishTokenBound`) has a null `ExchangeId` although a token request causes it. The searches of BL-3003 and BL-3006 looked at `StoreChangedEvent` only; the other event types have not been checked. Add to `touches` what the check finds.

## Acceptance criteria

- [x] A named test that failed before the fix shows the DPoP event carrying the ID of its token request.
- [x] The Notes list every event type with an `ExchangeId` and, for each place that publishes it with null, whether a request causes it.
- [x] Each gap that list shows is fixed with a test, or filed as a task.
- [x] New and changed code has 100% line and branch coverage, measured before this box is ticked.

## Notes

Checked on 2026-12-24 every place in the production code that constructs an event. Twenty-two event types derive from `SurlEvent`; `HookFailedEvent` and `PeerRefusedEvent` have no `ExchangeId`. For the twenty that have one:

| Event | Where it can be null | Does a request cause it there? |
|---|---|---|
| `DpopEvent` | `OAuth2DpopBinding.PublishTokenBound` | Yes: a token request. Fixed here. `DpopAuthenticationSession` passes the request's ID. |
| `LoginJudgedEvent` | `AuthenticationPolicy.PublishJudgedLogin` without a `LoginExchange` | No: every protocol server's login and every HTTP authentication session passes one. |
| `FaultAppliedEvent` | `AuthenticationPolicy` (refused login), `MailboxStore.Events`, `MessageBus.Events`, `ContentStoreEventsAndFaults` | No: protocol servers pass their exchange to these; null is a seed, a host's own call or a timer. Every other publisher passes `context.ExchangeId`. |
| `ConsumerGroupChangedEvent` | `KafkaGroupCoordinator`: `MemberRemoved` and `GenerationStarted` | No: session expiry and the rebalance timeout. A request ends a phase only when every remaining member has joined, so it removes none. |
| `StoreChangedEvent` | Seeding, reset, restore and expiry | No (checked by BL-3003 and BL-3006). |
| `ClientHintRuleAppliedEvent`, `CookieReceivedEvent`, `ExchangeBytesEvent`, `ExchangeEndedEvent`, `ExchangeStartedEvent`, `MasqueTunnelEvent`, `ObliviousDnsEvent`, `ObliviousRequestEvent`, `PrivacyPassEvent`, `SshForwardedChannelEvent`, `TunnelSessionEvent`, `WebSocketOpenedEvent`, `WebSocketSubprotocolEvent` | Nowhere | Each publisher passes its exchange's ID. |

The one gap is fixed here, so no task is filed.

`AnswerAsync_ABoundTokenInAnExchange_NamesTheExchangeInTheTokenBoundEvent` failed before the fix.

Measured: `Measure-CodeQuality.ps1 -Library Surl.OpenIdProvider.UnitLibrary`, 0 failing members (line, branch, complexity, CRAP).

## Log

- 2026-12-24: Created.
- 2026-12-24: Backlog -> Doing.
- 2026-12-24: Fixed the DPoP event, listed every event type; fast suite 40607 passed, 0 failed, 12 skipped.
- 2026-12-24: Doing -> Done. DPoP token-bound event names its token request; all event types checked.
