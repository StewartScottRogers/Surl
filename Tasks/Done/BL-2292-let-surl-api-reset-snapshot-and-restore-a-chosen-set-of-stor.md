---
id: BL-2292
title: Let Surl.Api reset, snapshot and restore a chosen set of stores
priority: Normal
assignee: Claude
pipeline: feature
depends-on: [BL-2291]
touches: [Application/Surl.Api, Application/Surl.Api.UnitTests, Application/Surl.Composition.UnitLibrary]
requirement: FR-061
created: 2026-11-29
completed: 2026-12-02
---
# BL-2292 — Let Surl.Api reset, snapshot and restore a chosen set of stores

## Goal

A .NET test resets, snapshots and restores the stores it names on a `SurlServer`, with a data directory too for the
stores held in memory.

## Context

ADR-0195 decision 8's `Surl.Api` table is the specification:
`SurlServer.ResetAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken = default)`,
`SnapshotAsync(IReadOnlyCollection<StoreKind> stores, CancellationToken = default)`,
`RestoreAsync(SurlSnapshot snapshot, IReadOnlyCollection<StoreKind> stores, CancellationToken = default)` and
`SurlSnapshot.Stores` (`IReadOnlyList<StoreKind>`). Each goes straight to the `ComposedStores` member BL-2291 adds.
`SurlSnapshot` already has an internal `Stores` property of type `ComposedSnapshot`: rename it. The restore keeps
today's `ArgumentException` for another server's snapshot. The overloads without a set are unchanged.

Update the XML docs of `SurlServer.ResetAsync`, `SnapshotAsync`, `RestoreAsync`, of `SurlSnapshot` (its summary says
it is a copy of every store) and of `SurlServer.Directory`, `Zones` and the options that say a data directory refuses
the reset, plus `Application/Surl.Api/README.md` ("Seed, reset, snapshot") and `CLAUDE.md`.

Stand-in: this is the embedded host's control of one store at a time; events and faults are unchanged.

## Acceptance criteria

- [x] The three overloads and `SurlSnapshot.Stores` exist with XML docs naming ADR-0195's exceptions.
- [x] Tests in `Surl.Api.UnitTests` seed two stores, reset one and show the other keeps its seed, and do the same with a set snapshot and a set restore from a whole snapshot.
- [x] A test with `DataDirectory` set resets and restores `StoreKind.Accounts`, and shows `ResetAsync` without a set still refused with a message starting `Content: `.
- [x] A test shows a store the server does not hold refused with `InvalidOperationException` and an empty set with `ArgumentException`.
- [x] `Application/Surl.Api/README.md` states how to name stores and which of them a data directory refuses.
- [x] `dotnet build` is clean and the fast tests pass with `Surl.Api` at 100% line and branch coverage.

## Notes

- Added Surl.Composition.UnitLibrary to touches: comment and CLAUDE.md edits only, saying Surl.Api now offers the chosen set. No other Doing task touches it.
- Renamed the internal SurlSnapshot.Stores to ComposedSnapshot; public Stores is IReadOnlyList<StoreKind>.

## Log

- 2026-11-29: Created.
- 2026-11-29: Backlog -> Doing.
- 2026-12-02: Doing -> Done. Surl.Api reset, snapshot and restore of a chosen set of stores; build clean, 459 Api tests pass
