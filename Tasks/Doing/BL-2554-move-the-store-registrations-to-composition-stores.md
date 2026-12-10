---
id: BL-2554
title: Move the store registrations to Composition.Stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2553]
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests, Application/Surl.Composition.Stores.UnitLibrary, Application/Surl.Composition.Stores.UnitTests]
requirement: none
created: 2026-12-10
completed:
---
# BL-2554 — Move the store registrations to Composition.Stores

## Goal

Every `*StoreRegistration` and `CoreStoreRegistrations`, with their tests, live in Surl.Composition.Stores.

## Context

Plan C3 (section 3), S1 in section 2.2: all `*StoreRegistration.cs` (about 22) and CoreStoreRegistrations move, and the Stores project references the protocol libraries that own store types (Ldap, Extended Redis, DnsQuery, Kafka, Amqp0, Mqtt5, Oci, S3, Azure, Gcs, Mcp) as well as Abstractions, Content, Core, MailStore and MessageBus. Registration tests move with them. Use `git mv`. Risk: internal members crossing the boundary; list them first, split if more than about 30. Depends on BL-2553.

## Acceptance criteria

- [ ] All `*StoreRegistration.cs` files, `CoreStoreRegistrations` and their tests are in the Stores projects; none remain in Composition.
- [ ] `dotnet build Surl.slnx -warnaserror` is clean and Comp and Stores fast tests pass.
- [ ] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` and `-Library Surl.Composition.Stores.UnitLibrary` (full assembly names) show 100% line and branch coverage, complexity 10 or under, CRAP 30 or under.
- [ ] `ProtocolIsolationTests` pass.
- [ ] Internal members that crossed the boundary are listed in Notes.

## Notes

Freeze area: `Application/Surl.Composition.*` (Tasks/Freeze.md, see BL-2553).

## Log

- 2026-12-10: Created.
- 2026-12-10: Backlog -> Deferred. Waiting for Stewart's go on the project split plan
- 2026-12-10: Deferred -> Backlog. M1 (BL-2550) decided the splits go ahead as planned
- 2026-12-10: Backlog -> Doing.
