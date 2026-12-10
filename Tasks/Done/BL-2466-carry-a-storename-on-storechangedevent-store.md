---
id: BL-2466
title: Carry a StoreName on StoreChangedEvent.Store
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2463, BL-2464, BL-2465]
touches: []
requirement: FR-060
created: 2026-12-09
completed: 2026-12-09
---
# BL-2466 — Carry a StoreName on StoreChangedEvent.Store

## Goal

`StoreChangedEvent.Store` is a `StoreName`, so a store no enum names can publish store changes, and every host
writes the event's JSON byte for byte as before.

## Context

ADR-0200 decision 1, ADR-0171 (how `WriteMembers` reaches the hosts). In
`Foundation/Surl.Protocol.Abstractions.UnitLibrary/StoreChangedEvent.cs`, change the `Store` parameter to
`StoreName`, write it with the `ISurlEventMemberWriter` member ADR-0200 names (the written text is today's
snake_case), and keep `Account` returning `Name` when the store is `accounts`.

Every publisher writes `new StoreChangedEvent(StoreKind.X, ...)`, in `Surl.Content`, `Surl.MailStore`,
`Surl.MessageBus`, `Surl.Authentication`, `Surl.Protocol.Ldap`, `Surl.Extended.Protocol.Redis`, `DnsQuery`,
`Amqp0` and `Surl.Composition`. These keep compiling through BL-2461's conversion and need no edit.
`Surl.Control` and `Surl.Api` already compare `StoreName`s (BL-2463, BL-2464).

`touches` is empty on purpose: a solution-wide type change runs alone. Test assertions such as
`Assert.AreEqual(StoreKind.Mail, change.Store)` (in `Surl.Api.UnitTests`, `Surl.Composition.UnitTests`,
`Surl.Extended.Protocol.Redis.UnitTests`, `Surl.Extended.Protocol.DnsQuery.UnitTests` and
`Surl.Protocol.Ldap.UnitTests` at filing) may need a mechanical edit to compare `StoreName`s. That edit, and any
other the whole-solution fast tests show, is in scope. No production behaviour elsewhere changes.

## Acceptance criteria

- [x] `StoreChangedEvent.Store` is typed `StoreName`, and `SurlEventContractTests` passes, extended as ADR-0200 says for the member writer.
- [x] The JSON tests of `RecordedEventWriter` (`Surl.Mcp.UnitTests`) and `ControlEventWriter` (`Surl.Control.UnitTests`) pass with expected bytes unchanged for every built-in store.
- [x] A new test in `Surl.Protocol.Abstractions.UnitTests` shows a `StoreChangedEvent` for the store `calendar` writes `calendar` as its store, and its `Account` is `null`.
- [x] `dotnet build -warnaserror` is clean for the whole solution.
- [x] Fast tests pass and `Measure-CodeQuality.ps1` reports 100% line and branch coverage for `Surl.Protocol.Abstractions.UnitLibrary` and every library this task edits, with no test needing `TestCategory=Integration`.

## Notes

- No upstream curl measurement applies: the event stream is not on the wire.
- Stand-in: "Observable": a custom store's changes join the one event stream.

## Log

- 2026-12-09: Created.
- 2026-12-09: ADR-0200 decisions 1 and 6 (BL-2460): add `void Name(string name, string value)` to `ISurlEventMemberWriter` (written exactly as `Choice` writes the same text) and implement it in `RecordedEventWriter`, `ControlEventMemberWriter` and every test double; `WriteMembers` writes `store` with it. This task also deletes the `StoreKind` bridge overloads of `ComposedStores` and `IControlTarget`.
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Writer member Name added to ISurlEventMemberWriter, RecordedEventWriter, ControlEventMemberWriter and test doubles; StoreChangedEvent.Store is StoreName; the StoreKind bridge overloads of ComposedStores are deleted (Surl.Api converts its StoreKind collections itself). Measure-CodeQuality: 100% line and branch, 0 failing for Protocol.Abstractions, Composition, Control, Mcp.UnitLibrary and Api.
- 2026-12-09: Doing -> Done. StoreChangedEvent.Store is a StoreName; every host writes the same JSON; StoreKind bridge overloads of ComposedStores deleted
