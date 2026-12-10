---
id: BL-2526
title: Refuse an additional store folder that collides with a built-in or leaves .surl
priority: Normal
assignee: Claude
pipeline: feature
depends-on: []
touches: [Application/Surl.Composition.UnitLibrary, Application/Surl.Composition.UnitTests]
requirement: FR-061
created: 2026-12-09
completed: 2026-12-09
---
# BL-2526 — Refuse an additional store folder that collides with a built-in or leaves .surl

## Goal

A host's or test's own store can never write into a built-in store's folder or outside `.surl`, and every name the
start reserves is refused up front with exit 2.

## Context

From the 2026-12-09 correctness review:
- `ContentFileSystemStoreFolder.ForStore` (lines 61-67) never checks `FolderName` (or the store name used in its place).
  `StoreRegistry.Add` refuses well-known store names only, so a store named `objects`, `ldap`, `dns` or `lock` shares a
  built-in's folder (one named `objects` that saves `index` replaces `D/.surl/objects/index`, and the next start fails
  (37)), and a `FolderName` of `..` leaves `.surl`.
- `served_content` is an undocumented reserved name: `ComposedProtocolServices.AddServedContent` registers it, so a store
  of that name is refused as "registered twice", and depending on it passes the first registry's check but is missing
  from the second, so `new ComposedStores(registry)` throws `StoreRegistrationException`, uncaught in `ComposeServing`,
  leaking the TLS objects made just before.

## Acceptance criteria

- [x] A `FolderName` must follow the `StoreName` rule; a folder name used by a built-in store (`bus`, `mail`, `ldap`,
      `objects`, `dns`, `amqp0`, `lock` and any other under `.surl`, listed from the code) is refused, as is a store whose
      own name would map to one.
- [x] `served_content` is either refused as reserved with ADR-0200's refusal text or no longer reserved; a dependency on it
      cannot reach an uncaught `StoreRegistrationException`.
- [x] Each refusal is exit 2 before anything binds, flagged `IsStoreRegistrationRefusal`, with a test for each.
- [x] `Measure-CodeQuality.ps1 -Library Surl.Composition.UnitLibrary` reports 0 failing members.

## Log

- 2026-12-09: Created by the coordinator from the correctness review (considered findings 1 and 2).
- 2026-12-09: Backlog -> Doing.
- 2026-12-09: Delivered. Reserved folders (StoreFolderNames): bus, mail, ldap, objects, dns, amqp0, lock, plus each well-known store name; a folder name follows the StoreName rule. served_content stays reserved: refused as a built-in name, and a dependency or LoadsAfter on it is refused up front (no uncaught StoreRegistrationException). ADR-0200 amendment BL-2526. Measure-CodeQuality Surl.Composition.UnitLibrary after final rebase: 0 failing members. Fast tests: 83 projects Passed, 0 Failed.
- 2026-12-09: Doing -> Done. A host store whose folder collides with a built-in's, leaves .surl, or takes served_content is refused at exit 2 before anything binds
